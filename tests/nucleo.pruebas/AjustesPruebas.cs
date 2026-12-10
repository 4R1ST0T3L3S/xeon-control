using System;
using System.IO;
using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class AjustesPruebas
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
                string ruta = Path.Combine(carpeta, "no_existe", "ajustes.txt");
                Ajustes a = Ajustes.Cargar(ruta);
                Assert.Equal("automatico", a.Modo);
                Assert.Equal("sola", a.Grafica);
                Assert.True(a.Luces);
            }
            finally
            {
                Directory.Delete(carpeta, true);
            }
        }

        [Fact]
        public void GuardarYCargarConservaAmbosValores()
        {
            string carpeta = CrearCarpetaTemporal();
            try
            {
                string ruta = Path.Combine(carpeta, "sub", "ajustes.txt");
                var original = new Ajustes
                {
                    Ruta = ruta,
                    Modo = "noche",
                    Grafica = "80",
                    Luces = false,
                };
                original.Guardar();

                Ajustes cargado = Ajustes.Cargar(ruta);
                Assert.Equal("noche", cargado.Modo);
                Assert.Equal("80", cargado.Grafica);
                Assert.False(cargado.Luces);

                original.Luces = true;
                original.Guardar();
                Assert.True(Ajustes.Cargar(ruta).Luces);
            }
            finally
            {
                Directory.Delete(carpeta, true);
            }
        }

        [Fact]
        public void ModoDesconocidoVuelveAAutomatico()
        {
            string carpeta = CrearCarpetaTemporal();
            try
            {
                string ruta = Path.Combine(carpeta, "ajustes.txt");
                File.WriteAllText(ruta, "modo=raro\ngrafica=invalida\n");

                Ajustes cargado = Ajustes.Cargar(ruta);
                Assert.Equal("automatico", cargado.Modo);
                Assert.Equal("sola", cargado.Grafica);
                Assert.True(cargado.Luces);
            }
            finally
            {
                Directory.Delete(carpeta, true);
            }
        }
    }
}
