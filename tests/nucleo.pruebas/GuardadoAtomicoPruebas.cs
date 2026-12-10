using System;
using System.IO;
using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class GuardadoAtomicoPruebas
    {
        static void Guardar(string ruta, bool ventana)
        {
            if (ventana) new AjustesVentana { TrayGpu = true }.Guardar(ruta);
            else new Ajustes { Grafica = "80" }.Guardar(ruta);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PrimerGuardadoPublicaTodoYRetiraElTemporal(bool ventana)
        {
            using (var carpeta = new CarpetaTemporal())
            {
                Guardar(carpeta.Ruta, ventana);
                Assert.Equal(new[] { carpeta.Ruta }, Directory.GetFiles(carpeta.Nombre));
                if (ventana) Assert.True(AjustesVentana.Cargar(carpeta.Ruta).TrayGpu);
                else Assert.Equal("80", Ajustes.Cargar(carpeta.Ruta).Grafica);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SustitucionDenegadaConservaElOriginalYRetiraElTemporal(bool ventana)
        {
            using (var carpeta = new CarpetaTemporal())
            {
                byte[] anterior = { 11, 22, 33 };
                File.WriteAllBytes(carpeta.Ruta, anterior);
                using (File.Open(carpeta.Ruta, FileMode.Open, FileAccess.Read, FileShare.Read))
                    Assert.Throws<IOException>(() => Guardar(carpeta.Ruta, ventana));
                Assert.Equal(anterior, File.ReadAllBytes(carpeta.Ruta));
                Assert.Equal(new[] { carpeta.Ruta }, Directory.GetFiles(carpeta.Nombre));
            }
        }

        sealed class CarpetaTemporal : IDisposable
        {
            public readonly string Nombre = Directory.CreateDirectory(Path.Combine(
                Path.GetTempPath(), "XeonControlAjustes_" + Guid.NewGuid().ToString("N"))).FullName;
            public string Ruta => Path.Combine(Nombre, "ajustes.txt");
            public void Dispose() => Directory.Delete(Nombre, true);
        }
    }
}
