using System;
using System.IO;
using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class AjustesVentanaPruebas
    {
        static string CrearCarpetaTemporal()
        {
            string carpeta = Path.Combine(Path.GetTempPath(), "XeonControlPruebas_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(carpeta);
            return carpeta;
        }

        [Fact]
        public void ArchivoInexistenteDevuelvePredeterminados()
        {
            string carpeta = CrearCarpetaTemporal();
            try
            {
                string ruta = Path.Combine(carpeta, "no_existe", "ventana.txt");
                AjustesVentana a = AjustesVentana.Cargar(ruta);
                Assert.False(a.TrayCpu);
                Assert.False(a.TrayGpu);
                Assert.Equal("normal", a.UltimoManual);
            }
            finally
            {
                Directory.Delete(carpeta, true);
            }
        }

        [Fact]
        public void GuardarYCargarConservaLosCuatroValores()
        {
            string carpeta = CrearCarpetaTemporal();
            try
            {
                string ruta = Path.Combine(carpeta, "sub", "ventana.txt");
                var original = new AjustesVentana
                {
                    Ruta = ruta,
                    TrayCpu = true,
                    TrayGpu = true,
                    UltimoManual = "silencioso",
                };
                original.Guardar();

                AjustesVentana cargado = AjustesVentana.Cargar(ruta);
                Assert.True(cargado.TrayCpu);
                Assert.True(cargado.TrayGpu);
                Assert.Equal("silencioso", cargado.UltimoManual);
                Assert.DoesNotContain("luces=", File.ReadAllText(ruta));
            }
            finally
            {
                Directory.Delete(carpeta, true);
            }
        }

        [Fact]
        public void UltimoManualAutomaticoORaroVuelveANormal()
        {
            string carpeta = CrearCarpetaTemporal();
            try
            {
                string rutaAutomatico = Path.Combine(carpeta, "auto.txt");
                File.WriteAllText(rutaAutomatico, "ultimoManual=automatico\n");
                Assert.Equal("normal", AjustesVentana.Cargar(rutaAutomatico).UltimoManual);

                string rutaRaro = Path.Combine(carpeta, "raro.txt");
                File.WriteAllText(rutaRaro, "trayCpu=2\ntrayGpu=no\nluces=0\nultimoManual=raro\n");
                AjustesVentana cargado = AjustesVentana.Cargar(rutaRaro);
                Assert.False(cargado.TrayCpu);
                Assert.False(cargado.TrayGpu);
                Assert.Equal("normal", cargado.UltimoManual);
            }
            finally
            {
                Directory.Delete(carpeta, true);
            }
        }
    }
}
