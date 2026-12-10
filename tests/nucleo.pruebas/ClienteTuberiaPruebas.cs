using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class ClienteTuberiaPruebas
    {
        [Fact]
        public void AceptaUnEstadoConSoloLosCuatroCamposObligatorios()
        {
            Estado estado = Estado.DeTexto("seguridad=0;control=1;grafica=80;modo=noche");
            Assert.Equal("noche", estado.Modo);
            Assert.Equal("80", estado.Grafica);
            Assert.True(estado.Control);
            Assert.False(estado.Seguridad);
            Assert.Null(estado.Cpu);
        }

        [Theory]
        [InlineData("grafica=80;control=1;seguridad=0")]
        [InlineData("modo=noche;control=1;seguridad=0")]
        [InlineData("modo=noche;grafica=80;seguridad=0")]
        [InlineData("modo=noche;grafica=80;control=1")]
        [InlineData("modo=otro;grafica=80;control=1;seguridad=0")]
        [InlineData("modo=noche;grafica=0;control=1;seguridad=0")]
        [InlineData("modo=noche;grafica=80;control=si;seguridad=0")]
        [InlineData("modo=noche;grafica=80;control=1;seguridad=")]
        public void DescartaUnEstadoSiFaltaUnCampoOSuValorEsInvalido(string linea)
        {
            Assert.Null(Estado.DeTexto(linea));
        }

        [Fact]
        public void Acepta4096BytesDeRespuestaSeguidosDeFinDeLinea()
        {
            string linea = new string('á', 2048);
            using (var flujo = new MemoryStream(Encoding.UTF8.GetBytes(linea + "\r\n")))
                Assert.Equal(linea, ClienteTuberia.LeerRespuesta(flujo, Stopwatch.StartNew(), 2000));
        }

        [Fact]
        public void LeerNoRenuevaElPlazoQueYaGastoLaConexion()
        {
            var reloj = Stopwatch.StartNew();
            Thread.Sleep(30);
            using (var flujo = new MemoryStream(Encoding.UTF8.GetBytes("ok\n")))
                Assert.Throws<TimeoutException>(() => ClienteTuberia.LeerRespuesta(flujo, reloj, 10));
        }

        [Theory]
        [InlineData("\n")]
        [InlineData("")]
        public void RechazaUnaRespuestaDemasiadoLarga(string fin)
        {
            string linea = new string('á', 2048) + "x" + fin;
            using (var flujo = new MemoryStream(Encoding.UTF8.GetBytes(linea)))
                Assert.Throws<InvalidDataException>(() => ClienteTuberia.LeerRespuesta(flujo, Stopwatch.StartNew(), 2000));
        }

        [Theory]
        [InlineData("ok", ResultadoOrden.Aceptada)]
        [InlineData("aviso aplicado pero no guardado: acceso denegado", ResultadoOrden.AceptadaConAviso)]
        [InlineData("error luces ocupadas", ResultadoOrden.Error)]
        public void DistingueElAvisoDeUnErrorDeOrden(string texto, ResultadoOrden esperado)
        {
            Assert.Equal(esperado, ClienteTuberia.ClasificarOrden(texto));
        }
    }
}
