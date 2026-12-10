using System;
using System.Diagnostics;
using System.IO.Pipes;
using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class TuberiaPruebas
    {
        [Fact]
        public void ServidorRespondeVariasPeticionesYClienteEnSilencioNoBloquea()
        {
            string nombre = "XeonControlPrueba_" + Guid.NewGuid().ToString("N");
            using (new ServidorTuberia(nombre, peticion => "eco " + peticion))
            {
                Assert.Equal("eco hola", ClienteTuberia.Pedir(nombre, "hola"));
                Assert.Equal("eco segunda", ClienteTuberia.Pedir(nombre, "segunda"));

                // A client that connects and sends nothing must not block later clients for more than about 2 seconds.
                using (var mudo = new NamedPipeClientStream(".", nombre, PipeDirection.InOut))
                {
                    mudo.Connect(1000);
                    var reloj = Stopwatch.StartNew();
                    string respuesta = ClienteTuberia.Pedir(nombre, "despues", 3500);
                    reloj.Stop();

                    Assert.Equal("eco despues", respuesta);
                    Assert.True(reloj.ElapsedMilliseconds < 3000, $"Tardo {reloj.ElapsedMilliseconds} ms");
                }
            }
        }

        [Fact]
        public void PedirSinServidorLanzaTimeoutException()
        {
            string nombre = "XeonControlInexistente_" + Guid.NewGuid().ToString("N");
            Assert.Throws<TimeoutException>(() => ClienteTuberia.Pedir(nombre, "estado", 200));
        }
    }
}
