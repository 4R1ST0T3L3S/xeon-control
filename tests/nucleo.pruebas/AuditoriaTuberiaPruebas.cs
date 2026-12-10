using System;
using System.IO.Pipes;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class AuditoriaTuberiaPruebas
    {
        sealed class Equipo : IEquipo
        {
            public Lectura Leer() => new Lectura { Cpu = 50f };
            public void Ventiladores(float? porcentaje) { }
            public void Grafica(float? porcentaje) { }
        }

        sealed class Luces : ILuces
        {
            readonly Action aplicar;
            public Luces(Action aplicar) { this.aplicar = aplicar; }
            public bool Aplicar(bool encendidas) { aplicar(); return true; }
        }

        [Fact]
        public void LaConsultaDelPanelProsigueMientrasLasLucesResponden()
        {
            string nombre = "Auditoria." + Guid.NewGuid().ToString("N");
            using (var archivo = new ArchivoDeAuditoria())
            using (var enUsb = new ManualResetEventSlim())
            using (var terminarUsb = new ManualResetEventSlim())
            {
                var ajustes = new Ajustes { Ruta = archivo.Ruta };
                var usb = new Luces(() => { enUsb.Set(); terminarUsb.Wait(); });
                var motor = new Motor(new Equipo(), ajustes, null, false, new GestorLuces(usb, ajustes, null));
                motor.Paso();
                using (var servidor = new ServidorTuberia(nombre, motor.Atender))
                {
                    // Distingue un transporte inaccesible de la espera concreta del USB.
                    Assert.StartsWith("modo=", ClienteTuberia.Pedir(nombre, "estado", 2000));
                    Task<string> orden = Task.Factory.StartNew(() => ClienteTuberia.Pedir(nombre, "luces si", 10000),
                        TaskCreationOptions.LongRunning);
                    try
                    {
                        Assert.True(enUsb.Wait(3000));
                        Assert.StartsWith("modo=", ClienteTuberia.Pedir(nombre, "estado", 600));
                    }
                    finally
                    {
                        terminarUsb.Set();
                        orden.GetAwaiter().GetResult();
                    }
                }
            }
        }

        [Fact]
        public void UnAcuseSinLecturasNoEsUnMensajeDeEstado()
        {
            // "ok" pertenece al protocolo, pero es la respuesta a una orden de cambio.
            Estado estado = null;
            try
            {
                estado = Estado.DeTexto("ok");
            }
            catch (FormatException)
            {
                return;
            }
            Assert.Null(estado);
        }

        [Fact]
        public void ComunicaQueNoHaPodidoEmpezarAEscuchar()
        {
            string nombre = "Auditoria." + Guid.NewGuid().ToString("N") + "\0";
            ServidorTuberia servidor = null;
            try
            {
                // El carácter nulo hace imposible publicar este nombre en Windows.
                var fallo = Record.Exception(() => { servidor = new ServidorTuberia(nombre, _ => "ok"); });
                Assert.NotNull(fallo);
            }
            finally
            {
                servidor?.Dispose();
            }
        }

        [Fact]
        public void LaAclDeOrdenesNoConcedeEscrituraATodosLosAutenticados()
        {
            // Inspección local del descriptor. No abre conexiones ni cambia la identidad.
            var crear = typeof(ServidorTuberia).GetMethod("CrearSeguridad",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(crear);
            var seguridad = (PipeSecurity)crear.Invoke(null, null);
            var autenticados = new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null);
            foreach (PipeAccessRule regla in seguridad.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                bool escrituraGeneral = regla.AccessControlType == AccessControlType.Allow
                    && regla.IdentityReference.Equals(autenticados)
                    && (regla.PipeAccessRights & PipeAccessRights.WriteData) != 0;
                Assert.False(escrituraGeneral, "La ACL concede WriteData al grupo Usuarios autenticados.");
            }
        }
    }
}
