using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace XeonControl.Nucleo
{
    // Named pipe server that handles one UTF-8 line request per connection on a background thread.
    public sealed class ServidorTuberia : IDisposable
    {
        public const string NombreTuberia = "XeonControl";
        public const int EsperaLecturaMs = 2000;
        public const int MaximoPeticionBytes = 1024;

        readonly string nombre;
        readonly Func<string, string> atender;
        readonly PipeSecurity seguridad;
        readonly ManualResetEventSlim parada = new ManualResetEventSlim(false);
        readonly Thread hilo;
        bool cerrado;
        Stream conexionLuces;

        public ServidorTuberia(string nombre, Func<string, string> atender)
        {
            if (string.IsNullOrWhiteSpace(nombre)) throw new ArgumentNullException(nameof(nombre));
            this.nombre = nombre;
            this.atender = atender ?? throw new ArgumentNullException(nameof(atender));
            seguridad = CrearSeguridad();

            var inicio = new TaskCompletionSource<Exception>();
            hilo = new Thread(() => Bucle(inicio))
            {
                IsBackground = true,
                Name = "ServidorTuberia_" + nombre,
            };
            hilo.Start();
            if (!inicio.Task.Wait(2000))
            {
                PedirParada();
                throw new TimeoutException("Tiempo de espera agotado al abrir la tuberia.");
            }
            if (inicio.Task.Result != null)
                throw new IOException("No se pudo abrir la tuberia: " + inicio.Task.Result.Message, inicio.Task.Result);
        }

        public static void MantenerDisponible(string nombre, Func<string, string> atender, ManualResetEventSlim fin,
            Action<string> registrar, Action primerIntento)
        {
            bool reintentando = false;
            do
            {
                ServidorTuberia servidor;
                try
                {
                    servidor = new ServidorTuberia(nombre, atender);
                }
                catch (Exception ex)
                {
                    if (!reintentando)
                    {
                        registrar("Tuberia no disponible. El motor sigue regulando. Se reintentara cada 10 s. " + ex.Message);
                        reintentando = true;
                        primerIntento();
                    }
                    continue;
                }

                using (servidor)
                {
                    if (reintentando) registrar("Tuberia disponible tras el reintento.");
                    else primerIntento();
                    fin.Wait();
                }
                return;
            } while (!fin.Wait(10000));
        }

        internal static PipeSecurity CrearSeguridad()
        {
            var pipeSecurity = new PipeSecurity();

            pipeSecurity.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null),
                PipeAccessRights.ReadWrite, AccessControlType.Allow));
            pipeSecurity.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                PipeAccessRights.FullControl, AccessControlType.Allow));
            pipeSecurity.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                PipeAccessRights.FullControl, AccessControlType.Allow));
            // An interactive console host also needs to create the next listening instance.
            using (var identidad = WindowsIdentity.GetCurrent())
            {
                pipeSecurity.AddAccessRule(new PipeAccessRule(identidad.User,
                    PipeAccessRights.CreateNewInstance, AccessControlType.Allow));
            }

            var red = new SecurityIdentifier(WellKnownSidType.NetworkSid, null);
            pipeSecurity.AddAccessRule(new PipeAccessRule(
                red,
                PipeAccessRights.FullControl,
                AccessControlType.Deny));

            return pipeSecurity;
        }

        NamedPipeServerStream CrearInstancia()
        {
            return new NamedPipeServerStream(
                nombre,
                PipeDirection.InOut,
                NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,
                4096,
                4096,
                seguridad);
        }

        void Bucle(TaskCompletionSource<Exception> inicio)
        {
            NamedPipeServerStream actual = null;
            try
            {
                while (!parada.IsSet)
                {
                    try
                    {
                        if (actual == null) actual = CrearInstancia();
                        IAsyncResult espera = actual.BeginWaitForConnection(null, null);
                        inicio.TrySetResult(null);
                        if (WaitHandle.WaitAny(new[] { parada.WaitHandle, espera.AsyncWaitHandle }) == 0)
                        {
                            break;
                        }
                        actual.EndWaitForConnection(espera);

                        // Keep another instance listening while this client is served, so the
                        // pipe never disappears between two requests.
                        NamedPipeServerStream conectada = actual;
                        actual = null;
                        try { actual = CrearInstancia(); } catch { }

                        AtenderCliente(conectada);
                    }
                    catch (Exception ex)
                    {
                        if (inicio.TrySetResult(ex)) return;
                        // A client that connected to the waiting instance and left before its
                        // turn makes the wait fail. No client may end the server: drop that
                        // instance, pause a moment and listen again.
                        if (actual != null)
                        {
                            try { actual.Dispose(); } catch { }
                            actual = null;
                        }
                        if (parada.Wait(100)) break;
                    }
                }
            }
            finally
            {
                actual?.Dispose();
                Interlocked.Exchange(ref conexionLuces, null)?.Dispose();
                lock (parada)
                {
                    cerrado = true;
                    parada.Dispose();
                }
            }
        }

        internal void AtenderCliente(Stream tuberia)
        {
            try
            {
                string peticion = LeerPeticion(tuberia, out bool demasiadoLarga);
                if (peticion == null)
                {
                    if (demasiadoLarga) Responder(tuberia, "error peticion demasiado larga");
                    return;
                }

                string orden = peticion.Trim();
                if (orden == "luces" || orden.StartsWith("luces ", StringComparison.Ordinal))
                {
                    if (IniciarOrdenLuces(tuberia, peticion))
                        tuberia = null; // Ownership passed to the worker.
                    else
                        Responder(tuberia, "error luces ocupadas");
                }
                else Responder(tuberia, Resolver(peticion));
            }
            catch
            {
            }
            finally
            {
                tuberia?.Dispose();
            }
        }

        bool IniciarOrdenLuces(Stream tuberia, string peticion)
        {
            if (Interlocked.CompareExchange(ref conexionLuces, tuberia, null) != null) return false;
            try
            {
                new Thread(() => AtenderLuces(tuberia, peticion)) { IsBackground = true, Name = "Tuberia_Luces" }.Start();
                return true;
            }
            catch
            {
                Interlocked.CompareExchange(ref conexionLuces, null, tuberia);
                throw;
            }
        }

        void AtenderLuces(Stream tuberia, string peticion)
        {
            string respuesta = Resolver(peticion);
            // Shutdown can claim and close the connection while USB is still busy.
            // Otherwise release the slot before replying so an immediate follow-up can use it.
            if (Interlocked.CompareExchange(ref conexionLuces, null, tuberia) == tuberia)
                using (tuberia) Responder(tuberia, respuesta);
        }

        string Resolver(string peticion)
        {
            try { return atender(peticion) ?? ""; }
            catch (Exception ex) { return "error " + ex.Message; }
        }

        static void Responder(Stream tuberia, string respuesta)
        {
            try
            {
                // Never wait for the client to drain the pipe: it may have stopped reading.
                byte[] salida = Encoding.UTF8.GetBytes(respuesta + "\r\n");
                tuberia.WriteAsync(salida, 0, salida.Length).Wait(EsperaLecturaMs);
            }
            catch
            {
                // The client or the service may already have closed this connection.
            }
        }

        // Reads one request line, or returns null when the client says nothing in time or goes
        // away. A real request is a few dozen bytes, so one that reaches MaximoPeticionBytes
        // without a line end is refused instead of being collected in memory. The rest of it is
        // still read, and thrown away, until its line end or the time limit: answering while
        // the client is still sending would close the pipe under it, and it would see a broken
        // pipe instead of the error.
        static string LeerPeticion(Stream tuberia, out bool demasiadoLarga)
        {
            demasiadoLarga = false;
            var datos = new byte[MaximoPeticionBytes];
            int total = 0;
            var reloj = Stopwatch.StartNew();

            while (true)
            {
                int restante = EsperaLecturaMs - (int)reloj.ElapsedMilliseconds;
                if (restante <= 0) return null;

                Task<int> lectura = tuberia.ReadAsync(datos, total, datos.Length - total);
                if (!lectura.Wait(restante)) return null;
                int leidos = lectura.Result;
                if (leidos == 0) return null;

                int fin = Array.IndexOf(datos, (byte)'\n', total, leidos);
                if (fin >= 0)
                {
                    return demasiadoLarga ? null : new UTF8Encoding(false).GetString(datos, 0, fin).TrimEnd('\r');
                }

                total += leidos;
                if (total == datos.Length)
                {
                    demasiadoLarga = true;
                    total = 0;
                }
            }
        }

        void PedirParada()
        {
            lock (parada)
            {
                if (!cerrado) parada.Set();
            }
        }

        public void Dispose()
        {
            PedirParada();
            hilo.Join(2000);
        }
    }
}
