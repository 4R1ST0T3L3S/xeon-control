using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class TuberiaConcurrenciaPruebas
    {
        [Theory]
        [InlineData(WellKnownSidType.InteractiveSid, PipeAccessRights.ReadWrite, AccessControlType.Allow)]
        [InlineData(WellKnownSidType.LocalSystemSid, PipeAccessRights.FullControl, AccessControlType.Allow)]
        [InlineData(WellKnownSidType.BuiltinAdministratorsSid, PipeAccessRights.FullControl, AccessControlType.Allow)]
        [InlineData(WellKnownSidType.NetworkSid, PipeAccessRights.FullControl, AccessControlType.Deny)]
        public void LaAclContieneLosPermisosLocalesYLaDenegacionDeRed(WellKnownSidType grupo,
            PipeAccessRights derechos, AccessControlType tipo)
        {
            var sid = new SecurityIdentifier(grupo, null);
            var reglas = ServidorTuberia.CrearSeguridad().GetAccessRules(true, true, typeof(SecurityIdentifier));
            Assert.Contains(reglas.Cast<PipeAccessRule>(), regla => regla.IdentityReference.Equals(sid)
                && regla.AccessControlType == tipo && (regla.PipeAccessRights & derechos) == derechos);
        }

        [Fact]
        public void ReabreLaTuberiaTrasUnFalloInicial()
        {
            string nombre = "XeonControl.prueba." + Guid.NewGuid().ToString("N");
            using (var fin = new ManualResetEventSlim())
            using (var primerIntento = new ManualResetEventSlim())
            using (var recuperada = new ManualResetEventSlim())
            {
                var registro = new ConcurrentQueue<string>();
                Task tarea = null;
                try
                {
                    using (new NamedPipeServerStream(nombre, PipeDirection.InOut, 1))
                    {
                        tarea = Task.Factory.StartNew(() => ServidorTuberia.MantenerDisponible(nombre, p => "ok",
                            fin, linea =>
                            {
                                registro.Enqueue(linea);
                                if (linea.StartsWith("Tuberia disponible")) recuperada.Set();
                            }, primerIntento.Set), TaskCreationOptions.LongRunning);
                        Assert.True(primerIntento.Wait(4000));
                        Assert.StartsWith("Tuberia no disponible", Assert.Single(registro));
                    }
                    Assert.True(recuperada.Wait(15000));
                    Assert.Equal(2, registro.Count);
                    // Windows rejects an incompatible access mode while the recovered listener owns the name.
                    Assert.Throws<UnauthorizedAccessException>(() =>
                    {
                        using (new NamedPipeServerStream(nombre, PipeDirection.In, 1)) { }
                    });
                }
                finally
                {
                    fin.Set();
                    tarea?.GetAwaiter().GetResult();
                }
                using (new NamedPipeServerStream(nombre, PipeDirection.In, 1)) { }
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void UnaSegundaOrdenDeLucesRespondeOcupadasMientrasLaPrimeraConservaSuConexion(bool enMemoria)
        {
            string nombre = "XeonControl.prueba." + Guid.NewGuid().ToString("N");
            using (var archivo = new ArchivoDeAuditoria())
            using (var iniciada = new ManualResetEventSlim())
            using (var continuar = new ManualResetEventSlim())
            {
                int ordenes = 0;
                var ajustes = new Ajustes { Ruta = archivo.Ruta };
                var luces = new Luces(() =>
                {
                    Interlocked.Increment(ref ordenes);
                    iniciada.Set();
                    continuar.Wait(5000);
                });
                var motor = new Motor(new Equipo(), ajustes, null, false, new GestorLuces(luces, ajustes, null));
                motor.Paso();
                string estadoEsperado = motor.EstadoActual.ATexto();
                using (var servidor = new ServidorTuberia(nombre, motor.Atender))
                {
                    string Pedir(string orden, int esperaMs = 2000)
                    {
                        if (!enMemoria) return ClienteTuberia.Pedir(nombre, orden, esperaMs);
                        var conexion = new ConexionEnMemoria(orden);
                        servidor.AtenderCliente(conexion);
                        Assert.True(conexion.Respuesta.Task.Wait(esperaMs));
                        return conexion.Respuesta.Task.Result;
                    }

                    Assert.Equal(estadoEsperado, Pedir("estado"));
                    Task<string> primera = Task.Factory.StartNew(() => Pedir("luces si", 10000),
                        TaskCreationOptions.LongRunning);
                    try
                    {
                        Assert.True(iniciada.Wait(3000));
                        var reloj = Stopwatch.StartNew();
                        Assert.Equal(estadoEsperado, Pedir("estado", 100));
                        Assert.True(reloj.ElapsedMilliseconds < 100, "Estado tardo " + reloj.ElapsedMilliseconds + " ms");
                        reloj.Restart();
                        Assert.Equal("error luces ocupadas", Pedir("luces no", 100));
                        Assert.True(reloj.ElapsedMilliseconds < 100, "Luces ocupadas tardo " + reloj.ElapsedMilliseconds + " ms");
                        Assert.Equal(1, ordenes);
                    }
                    finally
                    {
                        continuar.Set();
                        Assert.Equal(GestorLuces.ErrorNoEncontrado, primera.GetAwaiter().GetResult());
                    }
                    Assert.Equal(GestorLuces.ErrorNoEncontrado, Pedir("luces no"));
                    Assert.Equal(2, ordenes);
                }
            }
        }

        sealed class Equipo : IEquipo
        {
            public Lectura Leer() => new Lectura { Cpu = 50f };
            public void Ventiladores(float? porcentaje) { }
            public void Grafica(float? porcentaje) { }
        }

        sealed class Luces : ILuces
        {
            readonly Action esperar;

            public Luces(Action esperar) { this.esperar = esperar; }

            public bool Aplicar(bool encendidas)
            {
                esperar();
                return false;
            }
        }

        sealed class ConexionEnMemoria : MemoryStream
        {
            readonly int inicioRespuesta;
            public readonly TaskCompletionSource<string> Respuesta = new TaskCompletionSource<string>();

            public ConexionEnMemoria(string orden)
            {
                byte[] datos = Encoding.UTF8.GetBytes(orden + "\n");
                Write(datos, 0, datos.Length);
                inicioRespuesta = datos.Length;
                Position = 0;
            }

            protected override void Dispose(bool disposing)
            {
                byte[] datos = ToArray();
                Respuesta.TrySetResult(Encoding.UTF8.GetString(datos, inicioRespuesta, datos.Length - inicioRespuesta).TrimEnd('\r', '\n'));
                base.Dispose(disposing);
            }
        }
    }
}
