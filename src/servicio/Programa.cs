// Service and console host for Xeon Control.
//
//   XeonControl.Servicio.exe consola [segundos] runs the fan regulation engine in the console,
//                                              drives the fans and serves the named pipe.
//                                              Refuses to start if FanControl.Service is running.
//                                              Stops after [segundos] if given, or on Ctrl+C,
//                                              and hands the fans back to the board.
//   XeonControl.Servicio.exe mirar [segundos]  runs the engine and named pipe in read-only mode
//                                              (never writes to any fan control). Stops after
//                                              [segundos] if given, or on Ctrl+C.
//   XeonControl.Servicio.exe pedir <palabras>  sends a request to the running engine over the
//                                              named pipe and prints the response.
//   XeonControl.Servicio.exe luces <si|no>     turns the PC case lights on or off directly over
//                                              USB HID without touching fans or the named pipe.
//
// When started by the Windows Service Manager without arguments, runs as the XeonControl service.
using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Threading;
using System.Threading.Tasks;
using XeonControl.Nucleo;

namespace XeonControl.Servicio
{
    static class Programa
    {
        delegate bool ManejadorConsola(int tipo);

        [DllImport("kernel32.dll")]
        static extern bool SetConsoleCtrlHandler(ManejadorConsola manejador, bool anadir);

        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        static extern bool TerminateProcess(IntPtr proceso, uint codigo);

        static ManejadorConsola manejadorConsola;
        static volatile Action esperarParada;
        static volatile GestorLuces gestorLucesActivo;

        static int Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                try { esperarParada?.Invoke(); }
                finally
                {
                    Registro.Escribir("Excepcion sin controlar: " + e.ExceptionObject);
                    Registro.Vaciar();
                }
            };

            if (args.Length == 0)
            {
                if (!Environment.UserInteractive)
                {
                    var servicio = new Servicio();
                    ServiceBase.Run(servicio);
                    return servicio.ExitCode;
                }

                ImprimirUso();
                return 1;
            }

            string comando = args[0];
            if (comando == "consola" || comando == "mirar")
            {
                int? segundos = null;
                if (args.Length >= 2)
                {
                    if (!int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int s) || s <= 0)
                    {
                        Console.WriteLine("El numero de segundos no es valido.");
                        return 1;
                    }
                    segundos = s;
                }
                return EjecutarConsola(soloLectura: comando == "mirar", segundos: segundos);
            }

            if (comando == "pedir")
            {
                if (args.Length < 2)
                {
                    ImprimirUso();
                    return 1;
                }
                string peticion = string.Join(" ", args, 1, args.Length - 1);
                return Pedir(peticion);
            }

            if (comando == "luces")
            {
                if (args.Length != 2 || (args[1] != "si" && args[1] != "no"))
                {
                    ImprimirUso();
                    return 1;
                }
                return EjecutarLuces(args[1] == "si");
            }

            ImprimirUso();
            return 1;
        }

        static void ImprimirUso()
        {
            Console.WriteLine("Uso:");
            Console.WriteLine("  XeonControl.Servicio.exe consola [segundos]");
            Console.WriteLine("  XeonControl.Servicio.exe mirar [segundos]");
            Console.WriteLine("  XeonControl.Servicio.exe pedir <peticion>");
            Console.WriteLine("  XeonControl.Servicio.exe luces <si|no>");
        }

        static int EjecutarLuces(bool encendidas)
        {
            if (new LucesCorsair().Aplicar(encendidas))
            {
                Console.WriteLine("ok");
                return 0;
            }

            Console.WriteLine(GestorLuces.ErrorNoEncontrado);
            return 1;
        }

        internal static void ReaplicarLuces()
        {
            gestorLucesActivo?.Reaplicar();
        }

        static int Pedir(string peticion)
        {
            string respuesta;
            try
            {
                respuesta = ClienteTuberia.Pedir(ServidorTuberia.NombreTuberia, peticion, 2000);
            }
            catch (Exception)
            {
                Console.WriteLine("No responde el motor de Xeon Control.");
                return 2;
            }

            Console.WriteLine(respuesta);
            return respuesta.StartsWith("error", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        }

        static int EjecutarConsola(bool soloLectura, int? segundos)
        {
            var parada = new ManualResetEventSlim(false);
            manejadorConsola = tipo =>
            {
                parada.Set();
                // On window close Windows can kill the process as soon as the handler returns.
                if (tipo != 0 && tipo != 1) esperarParada?.Invoke();
                return true;
            };
            SetConsoleCtrlHandler(manejadorConsola, true);
            try
            {
                int salida = EjecutarBucle(soloLectura, segundos, true, parada, (codigo, motivo) =>
                {
                    if (codigo != 0) Console.WriteLine(motivo);
                });
                if (salida != 0) Registro.Vaciar();
                return salida;
            }
            finally
            {
                SetConsoleCtrlHandler(manejadorConsola, false);
            }
        }

        internal static int EjecutarBucle(
            bool soloLectura,
            int? segundos,
            bool imprimirConsola,
            ManualResetEventSlim parada,
            Action<int, string> alIniciar)
        {
            if (!soloLectura && OtroProgramaDeVentiladoresActivo())
            {
                alIniciar?.Invoke(2, "Otro programa de ventiladores (FanControl.Service) esta en ejecucion.");
                return 2;
            }

            EquipoReal equipo = null;
            Motor motor = null;
            Thread hiloTuberia = null;
            Thread hiloLuces = null;
            var finBucle = new ManualResetEventSlim(false);
            var vigilante = new Vigilante();
            var limpio = new ManualResetEventSlim(false);
            Thread propietario = Thread.CurrentThread;
            Mutex escritor = null;
            bool adquirido = false;
            bool pasoIniciado = false;
            bool avisado = false;

            esperarParada = () =>
            {
                parada.Set();
                if (Thread.CurrentThread != propietario) limpio.Wait(4500);
            };

            try
            {
                if (!soloLectura)
                {
                    try
                    {
                        escritor = new Mutex(false, @"Global\XeonControl.Escritor");
                        adquirido = escritor.WaitOne(0);
                    }
                    catch (AbandonedMutexException) { adquirido = true; }
                    catch (UnauthorizedAccessException)
                    {
                        alIniciar?.Invoke(2, "Acceso denegado al mutex de escritor de Xeon Control. No se abrira el equipo.");
                        return 2;
                    }
                    if (!adquirido)
                    {
                        alIniciar?.Invoke(2, "Otra instancia de Xeon Control tiene el control de los ventiladores.");
                        return 2;
                    }
                }
                equipo = new EquipoReal(soloLectura);
                Ajustes ajustes = Ajustes.Cargar();
                GestorLuces luces = soloLectura ? null : new GestorLuces(new LucesCorsair(), ajustes, Registro.Escribir);
                gestorLucesActivo = luces;
                motor = new Motor(equipo, ajustes, Registro.Escribir, soloLectura, luces);

                var reloj = Stopwatch.StartNew();
                if (parada.IsSet)
                {
                    alIniciar?.Invoke(0, null);
                    return 0;
                }
                pasoIniciado = true;
                motor.Paso();
                var hiloVigilante = new Thread(() => Vigilar(vigilante, finBucle, parada, imprimirConsola))
                {
                    IsBackground = true,
                    Name = "XeonControl_Vigilante",
                };
                hiloVigilante.Start();
                Estado inicial = motor.EstadoActual;
                if (!Regulador.TemperaturaValida(inicial.Cpu))
                {
                    const string motivo = "Sin temperatura valida del procesador al arrancar. Se necesitan permisos de administrador y el controlador PawnIO.";
                    Registro.Escribir(motivo);
                    avisado = true;
                    alIniciar?.Invoke(3, motivo);
                    return 3;
                }

                var primerIntento = new TaskCompletionSource<bool>();
                hiloTuberia = new Thread(() => ServidorTuberia.MantenerDisponible(
                    ServidorTuberia.NombreTuberia, motor.Atender, finBucle, Registro.Escribir, () => primerIntento.SetResult(true)))
                {
                    IsBackground = true,
                    Name = "XeonControl_Tuberia",
                };
                hiloTuberia.Start();
                primerIntento.Task.Wait();
                if (luces != null)
                {
                    hiloLuces = new Thread(() =>
                    {
                        while (!finBucle.IsSet)
                        {
                            luces.Mantener(DateTime.UtcNow);
                            if (finBucle.Wait(5000))
                            {
                                break;
                            }
                        }
                    })
                    {
                        IsBackground = true,
                        Name = "XeonControl_Luces",
                    };
                    hiloLuces.Start();
                }
                avisado = true;
                alIniciar?.Invoke(0, null);

                if (imprimirConsola)
                {
                    ImprimirLinea(inicial, soloLectura);
                }

                int pasos = 1;
                while (!parada.IsSet && (!segundos.HasValue || pasos < segundos.Value))
                {
                    int restante = 1000 - (int)reloj.ElapsedMilliseconds;
                    if (restante > 0 && parada.Wait(restante))
                    {
                        break;
                    }

                    reloj.Restart();
                    motor.Paso();
                    vigilante.PasoCompletado();
                    pasos++;

                    if (imprimirConsola)
                    {
                        ImprimirLinea(motor.EstadoActual, soloLectura);
                    }
                }

                if (!parada.IsSet && segundos.HasValue)
                {
                    int restanteFinal = 1000 - (int)reloj.ElapsedMilliseconds;
                    if (restanteFinal > 0)
                    {
                        parada.Wait(restanteFinal);
                    }
                }

                return 0;
            }
            catch (Exception ex)
            {
                // Anything unexpected ends the engine in an orderly way: the finally block
                // below hands the fans back to the board.
                Registro.Escribir("Error en el motor: " + ex);
                if (!avisado) alIniciar?.Invoke(4, "Error al iniciar el motor: " + ex.Message);
                return 4;
            }
            finally
            {
                lock (parada) finBucle.Set();
                gestorLucesActivo = null;
                if (hiloTuberia != null && hiloTuberia.IsAlive)
                {
                    try { hiloTuberia.Join(2000); } catch { }
                }
                if (hiloLuces != null && hiloLuces.IsAlive)
                {
                    try { hiloLuces.Join(2000); } catch { }
                }
                if (pasoIniciado)
                {
                    try { motor.Soltar(); } catch { }
                }
                try { equipo?.Dispose(); } catch { }
                if (adquirido) escritor.ReleaseMutex();
                escritor?.Dispose();
                limpio.Set();
                esperarParada = null;
            }
        }

        static void Vigilar(Vigilante vigilante, ManualResetEventSlim finBucle, ManualResetEventSlim parada, bool imprimirConsola)
        {
            while (!finBucle.Wait(1000))
            {
                if (!vigilante.Tic()) continue;
                if (finBucle.IsSet || (!imprimirConsola && parada.IsSet)) return;

                const string mensaje = "Motor bloqueado: ningun paso completado en 10 s. Se cierra el proceso para que Windows reinicie el servicio.";
                Registro.Escribir(mensaje);
                // A stalled console output must not hold up process termination either.
                Task impresion = imprimirConsola ? Task.Run(() => Console.WriteLine(mensaje)) : null;
                Registro.Vaciar();
                try { impresion?.Wait(500); } catch (AggregateException) { }

                lock (parada)
                {
                    // A service stop or loop cleanup can win while the diagnostic is being flushed.
                    if (!finBucle.IsSet && (imprimirConsola || !parada.IsSet))
                    {
                        // Successful self-termination never returns.
                        if (!TerminateProcess(GetCurrentProcess(), 5)) Environment.Exit(5);
                    }
                }
                return;
            }
        }

        static bool OtroProgramaDeVentiladoresActivo()
        {
            try
            {
                foreach (ServiceController sc in ServiceController.GetServices())
                {
                    using (sc)
                    {
                        if (string.Equals(sc.ServiceName, "FanControl.Service", StringComparison.OrdinalIgnoreCase)
                            && sc.Status != ServiceControllerStatus.Stopped)
                        {
                            return true;
                        }
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        static void ImprimirLinea(Estado e, bool soloLectura)
        {
            string prefijo = soloLectura ? "(solo lectura) " : "";
            string cpu = Formatear(e.Cpu, "0.0");
            string pedido = Formatear(e.Pedido, "0");
            string rpm = Formatear(e.Rpm, "0");
            string uso = Formatear(e.Uso, "0");
            string gpu = Formatear(e.Gpu, "0");
            string gpuVent = Formatear(e.GpuVentilador, "0");
            string gpuRpm = Formatear(e.GpuRpm, "0");

            Console.WriteLine(
                "{0}[{1}] nucleo {2} C  ventiladores {3} %  {4} rpm  uso {5} %  | grafica {6} {7} C {8} % {9} rpm",
                prefijo,
                e.Modo,
                cpu,
                pedido,
                rpm,
                uso,
                e.Grafica,
                gpu,
                gpuVent,
                gpuRpm);
        }

        static string Formatear(float? valor, string formato)
        {
            return valor.HasValue ? valor.Value.ToString(formato, CultureInfo.InvariantCulture) : "-";
        }
    }
}
