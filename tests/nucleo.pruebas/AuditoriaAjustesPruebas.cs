using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    sealed class ArchivoDeAuditoria : IDisposable
    {
        public string Ruta { get; }

        public ArchivoDeAuditoria()
        {
            var raiz = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (raiz != null && !File.Exists(Path.Combine(raiz.FullName, "actualizar.ps1")))
                raiz = raiz.Parent;
            if (raiz == null)
                throw new InvalidOperationException("Ejecutar desde la copia de Xeon Control.");
            string carpeta = Directory.CreateDirectory(Path.Combine(raiz.FullName, ".dotnet")).FullName;
            Ruta = Path.Combine(carpeta, "auditoria-" + Guid.NewGuid().ToString("N") + ".txt");
        }

        public void Dispose() => File.Delete(Ruta);
    }

    public class AuditoriaAjustesPruebas
    {
        sealed class Equipo : IEquipo
        {
            public Lectura Leer() => new Lectura { Cpu = 50f };
            public void Ventiladores(float? porcentaje) { }
            public void Grafica(float? porcentaje) { }
        }

        sealed class Luces : ILuces
        {
            public bool Aplicar(bool encendidas) => true;
        }

        [Theory]
        [InlineData("modo noche")]
        [InlineData("grafica 80")]
        [InlineData("luces no")]
        public void ElAvisoConservaElCambioYRegistraElFallo(string orden)
        {
            var registro = new List<string>();
            var ajustes = new Ajustes { Ruta = AppDomain.CurrentDomain.BaseDirectory };
            var luces = new GestorLuces(new Luces(), ajustes, registro.Add);
            var motor = new Motor(new Equipo(), ajustes, registro.Add, false, luces);
            string respuesta = motor.Atender(orden);
            const string prefijo = "aviso aplicado pero no guardado: ";
            Assert.StartsWith(prefijo, respuesta);
            Assert.InRange(respuesta.Substring(prefijo.Length).Trim().Length, 1, 120);
            Assert.Contains(registro, linea => linea.StartsWith("Error al guardar ajustes: "));
            Estado estado = motor.EstadoActual;
            if (orden == "modo noche") Assert.Equal("noche", estado.Modo);
            if (orden == "grafica 80") Assert.Equal("80", estado.Grafica);
            if (orden == "luces no") Assert.Equal(false, estado.Luces);
        }

        [Theory]
        [InlineData("modo noche")]
        [InlineData("grafica 80")]
        [InlineData("luces no")]
        public void AvisaSiElCambioNoQuedaGuardado(string orden)
        {
            // La ruta ya existe y es un directorio. El fallo de escritura es determinista.
            var ajustes = new Ajustes { Ruta = AppDomain.CurrentDomain.BaseDirectory };
            var luces = new GestorLuces(new Luces(), ajustes, null);
            var motor = new Motor(new Equipo(), ajustes, null, false, luces);
            Assert.NotEqual("ok", motor.Atender(orden));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void UnLectorAbiertoConservaLaVersionAnterior(bool ventana)
        {
            using (var archivo = new ArchivoDeAuditoria())
            {
                Action<bool> guardar = segunda =>
                {
                    if (ventana)
                        new AjustesVentana { Ruta = archivo.Ruta, TrayCpu = segunda }.Guardar();
                    else
                        new Ajustes { Ruta = archivo.Ruta, Modo = segunda ? "turbo" : "noche" }.Guardar();
                };
                guardar(false);
                string anterior = File.ReadAllText(archivo.Ruta);
                using (var abierto = new FileStream(archivo.Ruta, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                using (var lector = new StreamReader(abierto, Encoding.UTF8))
                {
                    guardar(true);
                    Assert.NotEqual(anterior, File.ReadAllText(archivo.Ruta));
                    Assert.Equal(anterior, lector.ReadToEnd());
                }
            }
        }
    }
}
