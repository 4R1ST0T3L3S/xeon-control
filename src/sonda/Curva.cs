// Thermal step test: how hot the processor settles at each fan speed, at rest,
// under a light load and under full load. The result is the data the fan curves
// are drawn from.
//
//   Sonda.exe curva <folder> [service]
//   Sonda.exe carga <threads> <seconds>   load only, fans untouched: shows the watts
//                                         the load really draws.
//
// Writes muestras.csv (one line per second) and resumen.txt (one line per step)
// into <folder>. If a service name is given (FanControl.Service), it is stopped
// for the test and started again at the end.
//
// Safety: the fan is never lowered further once a core reaches Aviso; the load
// lives in this same process, so it dies with it; closing the window or Ctrl+C
// hands the fans back to the board and restarts the service.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Threading;
using LibreHardwareMonitor.Hardware;

namespace XeonControl.Sonda
{
    static class Curva
    {
        // This Xeon throttles at 80 °C (TjMax). Stay well clear of it.
        const float Aviso = 74;

        // A step ends when the average core temperature of the last Ventana samples
        // is within Estable of the window that ended 2 x Ventana samples earlier, but
        // never before MinSeg or after MaxSeg samples (a sample takes about 1.4 s).
        const int MinSeg = 75, MaxSeg = 210, Ventana = 15;
        const float Estable = 0.3f;

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        class Fase
        {
            public readonly string Nombre;
            public readonly int Hilos;
            public readonly int[] Pasos;
            public Fase(string nombre, int hilos, params int[] pasos) { Nombre = nombre; Hilos = hilos; Pasos = pasos; }
        }

        delegate bool Manejador(int tipo);
        [DllImport("kernel32.dll")]
        static extern bool SetConsoleCtrlHandler(Manejador manejador, bool anadir);
        static Manejador manejador;   // kept alive for the whole run

        static ISensor control;
        static ServiceController servicio;
        static readonly List<Thread> hilos = new List<Thread>();
        static volatile bool parar;
        internal static readonly ManualResetEventSlim Cancelacion = new ManualResetEventSlim(false);
        static readonly ManualResetEventSlim devuelto = new ManualResetEventSlim(false);

        internal static void Preparar(string nombreServicio)
        {
            manejador = AlCerrar;
            SetConsoleCtrlHandler(manejador, true);
            if (nombreServicio == null) return;

            servicio = new ServiceController(nombreServicio);
            var estado = servicio.Status;
            if (estado != ServiceControllerStatus.Stopped && estado != ServiceControllerStatus.StopPending)
                servicio.Stop();
            servicio.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20));
        }

        public static int Ejecutar(Computer pc, string carpeta)
        {
            control = Programa.Buscar(pc, "/lpc/nct6779d/0/control/1");
            ISensor giro = Programa.Buscar(pc, "/lpc/nct6779d/0/fan/1");
            ISensor tMax = Programa.Buscar(pc, "/intelcpu/0/temperature/0");
            ISensor tMedia = Programa.Buscar(pc, "/intelcpu/0/temperature/1");
            ISensor tPaquete = Programa.Buscar(pc, "/intelcpu/0/temperature/20");
            ISensor tPlaca = Programa.Buscar(pc, "/lpc/nct6779d/0/temperature/1");
            ISensor tGrafica = Programa.Buscar(pc, "/gpu-nvidia/0/temperature/0");
            ISensor vatios = Potencia(pc);
            if (control == null || control.Control == null || tMax == null || tMedia == null)
            {
                Console.WriteLine("Faltan el control de ventiladores o las temperaturas del procesador.");
                return 1;
            }

            var fases = new[]
            {
                // Second run. The first one (pruebas/curva-20261119-0903) already gave rest
                // at 40, 25, 15 and 5 %, but its load drew only 73 W and it lost the light phase.
                new Fase("reposo", 0, 10),
                new Fase("ligera", 4, 50, 35, 25, 15),
                new Fase("plena", Environment.ProcessorCount, 100, 80, 65, 50, 40, 30),
            };

            Directory.CreateDirectory(carpeta);
            Console.Title = "Xeon Control: prueba de curva (cerrar esta ventana = cancelar)";
            Console.WriteLine("Prueba de curva. Dura entre 30 y 55 minutos.");
            Console.WriteLine("Cerrar esta ventana la cancela y devuelve los ventiladores a como estaban.");
            Console.WriteLine("Calculo vectorial acelerado: " + Vector.IsHardwareAccelerated);
            Console.WriteLine();

            var resumen = new List<string>();
            resumen.Add("fase,hilos,pedido,rpm,nucleo_max,nucleo_media,paquete,vatios,placa,grafica,segundos,fin");
            string final = "completa";
            int segundo = 0;
            try
            {
                using (var csv = new StreamWriter(Path.Combine(carpeta, "muestras.csv")) { AutoFlush = true })
                {
                    csv.WriteLine("segundo,fase,hilos,pedido,control,rpm,nucleo_max,nucleo_media,paquete,vatios,placa,grafica");
                    foreach (var fase in fases)
                    {
                        if (Cancelacion.IsSet) { final = "cancelado"; break; }
                        if (fase.Hilos > 0 && float.IsNaN(V(tMax))) { final = "sin temperatura maxima"; break; }
                        Cargar(fase.Hilos);
                        foreach (int pedido in fase.Pasos)
                        {
                            control.Control.SetSoftware(pedido);
                            var filas = new List<float[]>();
                            string fin = "tiempo";
                            for (int s = 0; s < MaxSeg; s++)
                            {
                                Thread.Sleep(1000);
                                Programa.Actualizar(pc);
                                var f = new[] { V(control), V(giro), V(tMax), V(tMedia), V(tPaquete), V(vatios), V(tPlaca), V(tGrafica) };
                                if (fase.Hilos > 0 && float.IsNaN(f[2]))
                                {
                                    parar = true;
                                    fin = "sin temperatura maxima";
                                }
                                filas.Add(f);
                                csv.WriteLine(string.Format(Inv, "{0},{1},{2},{3},{4:0.#},{5:0},{6:0.#},{7:0.#},{8:0.#},{9:0.#},{10:0.#},{11:0.#}",
                                    ++segundo, fase.Nombre, fase.Hilos, pedido, f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7]));
                                if (s % 5 == 4)
                                    Console.WriteLine("[{0}, {1} hilos] ventilador {2} %  {3:0} rpm   max {4:0} C  media {5:0.0} C  {6:0} W   ({7} s)",
                                        fase.Nombre, fase.Hilos, pedido, f[1], f[2], f[3], f[5], s + 1);

                                if (fin == "sin temperatura maxima") break;
                                if (Cancelacion.IsSet) { fin = "cancelado"; break; }
                                if (servicio != null)
                                {
                                    servicio.Refresh();
                                    if (servicio.Status != ServiceControllerStatus.Stopped) { fin = "fancontrol"; break; }
                                }
                                if (f[2] >= Aviso) { fin = "caliente"; break; }
                                if (s + 1 >= MinSeg && Math.Abs(Media(filas, 3, 0) - Media(filas, 3, 2 * Ventana)) < Estable) { fin = "estable"; break; }
                            }

                            string linea = string.Format(Inv, "{0},{1},{2},{3:0},{4:0.0},{5:0.0},{6:0.0},{7:0.0},{8:0.0},{9:0.0},{10},{11}",
                                fase.Nombre, fase.Hilos, pedido, Media(filas, 1, 0), Media(filas, 2, 0), Media(filas, 3, 0),
                                Media(filas, 4, 0), Media(filas, 5, 0), Media(filas, 6, 0), Media(filas, 7, 0), filas.Count, fin);
                            resumen.Add(linea);
                            Console.WriteLine("  -> " + linea);

                            // Too hot for this fan speed: no lower steps in this phase.
                            if (fin == "caliente") break;
                            if (fin == "cancelado" || fin == "fancontrol" || fin == "sin temperatura maxima") { final = fin; break; }
                        }
                        if (final != "completa") break;
                        Enfriar(pc, tMax);
                    }
                }
            }
            finally
            {
                Limpiar();
                resumen.Add("FIN " + final);
                File.WriteAllLines(Path.Combine(carpeta, "resumen.txt"), resumen.ToArray());
            }

            Console.WriteLine();
            Console.WriteLine("Prueba terminada (" + final + "). Ventiladores devueltos. Esta ventana se cierra sola.");
            return 0;
        }

        // Load only, fans untouched.
        public static int Carga(Computer pc, int cuantos, int segundos)
        {
            ISensor tMax = Programa.Buscar(pc, "/intelcpu/0/temperature/0");
            ISensor vatios = Potencia(pc);
            Cargar(cuantos);
            try
            {
                var reloj = System.Diagnostics.Stopwatch.StartNew();
                while (reloj.Elapsed.TotalSeconds < segundos && V(tMax) < Aviso)
                {
                    Thread.Sleep(1000);
                    Programa.Actualizar(pc);
                    Console.WriteLine(string.Format(Inv, "{0:0} s  max {1:0} C  {2:0} W", reloj.Elapsed.TotalSeconds, V(tMax), V(vatios)));
                }
            }
            finally
            {
                Descargar();
            }
            return 0;
        }

        // Between phases and at the end: no load and full fan until the processor is cool again.
        static void Enfriar(Computer pc, ISensor tMax)
        {
            Descargar();
            control.Control.SetSoftware(100);
            for (int s = 0; s < 85 && !Cancelacion.IsSet; s++)
            {
                Thread.Sleep(1000);
                Programa.Actualizar(pc);
                if (V(tMax) < 50) break;
            }
        }

        static float V(ISensor s)
        {
            return s?.Value ?? float.NaN;
        }

        // Average of one column over a window of rows, counted back from the end.
        static float Media(List<float[]> filas, int columna, int desdeElFinal)
        {
            float suma = 0;
            int n = 0;
            for (int i = filas.Count - 1 - desdeElFinal; i >= 0 && n < Ventana; i--, n++) suma += filas[i][columna];
            return n == 0 ? float.NaN : suma / n;
        }

        static ISensor Potencia(Computer pc)
        {
            foreach (var h in pc.Hardware)
                if (h.HardwareType == HardwareType.Cpu)
                    foreach (var s in h.Sensors)
                        if (s.SensorType == SensorType.Power && s.Name.Contains("Package")) return s;
            return null;
        }

        static void Cargar(int cuantos)
        {
            Descargar();
            parar = false;
            for (int i = 0; i < cuantos; i++)
            {
                var t = new Thread(Quemar) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
                t.Start();
                hilos.Add(t);
            }
        }

        static void Descargar()
        {
            parar = true;
            foreach (var t in hilos) t.Join(2000);
            hilos.Clear();
        }

        // Twelve independent multiply-add chains of AVX2 vectors keep both floating-point
        // units of a core busy all the time. (A single square-root chain, the first try,
        // mostly waits on the divider: 36 threads of it drew only 73 W.)
        static void Quemar()
        {
            var m = new Vector<double>(1.0000001);
            var k = new Vector<double>(1e-9);
            Vector<double> a = Vector<double>.One, b = a, c = a, d = a, e = a, f = a, g = a, h = a, p = a, q = a, r = a, s = a;
            while (!parar)
            {
                for (int i = 0; i < 1000000; i++)
                {
                    a = a * m + k; b = b * m + k; c = c * m + k; d = d * m + k;
                    e = e * m + k; f = f * m + k; g = g * m + k; h = h * m + k;
                    p = p * m + k; q = q * m + k; r = r * m + k; s = s * m + k;
                }
                if (a[0] > 1e100) a = b = c = d = e = f = g = h = p = q = r = s = Vector<double>.One;
            }
            GC.KeepAlive(a + b + c + d + e + f + g + h + p + q + r + s);
        }

        static void Limpiar()
        {
            Descargar();
            try { control.Control.SetDefault(); } catch { }
        }

        // The probe has closed the hardware and released the writer mutex before restarting a service.
        internal static void ReanudarServicio()
        {
            try
            {
                if (servicio != null)
                {
                    servicio.Refresh();
                    if (servicio.Status == ServiceControllerStatus.Stopped) servicio.Start();
                }
            }
            catch (Exception ex) { Console.WriteLine("No se ha podido reanudar el servicio: " + ex.Message); }
            finally
            {
                servicio?.Dispose();
                devuelto.Set();
            }
        }

        // Window closed or Ctrl+C: Windows gives a few seconds before killing the process.
        static bool AlCerrar(int tipo)
        {
            Cancelacion.Set();
            parar = true;
            if (tipo != 0 && tipo != 1) devuelto.Wait(4500);
            return true;
        }
    }
}
