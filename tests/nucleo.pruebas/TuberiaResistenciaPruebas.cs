using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    // Clients that misbehave must never leave the engine without its pipe. The first test
    // reproduces a failure found on the live service on 2026-11-19.
    public class TuberiaResistenciaPruebas
    {
        static string NombreUnico()
        {
            return "XeonControl.prueba." + Guid.NewGuid().ToString("N");
        }

        [Fact]
        public void SobreviveAUnClienteQueSeVaAntesDeSuTurno()
        {
            string nombre = NombreUnico();
            using (new ServidorTuberia(nombre, peticion => "eco " + peticion))
            {
                // The first client connects and says nothing, so the server stays with it for
                // its whole read timeout. The second connects to the instance that is waiting
                // and leaves at once: the server finds a broken pipe when it gets there.
                using (var mudo = new NamedPipeClientStream(".", nombre, PipeDirection.InOut))
                {
                    mudo.Connect(2000);
                    using (var fugaz = new NamedPipeClientStream(".", nombre, PipeDirection.InOut))
                    {
                        fugaz.Connect(2000);
                    }
                    Thread.Sleep(ServidorTuberia.EsperaLecturaMs + 500);
                }

                Assert.Equal("eco hola", ClienteTuberia.Pedir(nombre, "hola", 5000));
                Assert.Equal("eco otra", ClienteTuberia.Pedir(nombre, "otra", 5000));
            }
        }

        [Fact]
        public void CortaUnaPeticionQueNoAcabaYSigueAtendiendo()
        {
            string nombre = NombreUnico();
            using (new ServidorTuberia(nombre, peticion => "eco " + peticion))
            {
                using (var cliente = new NamedPipeClientStream(".", nombre, PipeDirection.InOut))
                {
                    cliente.Connect(2000);
                    var datos = new byte[64 * 1024];
                    for (int i = 0; i < datos.Length; i++) datos[i] = (byte)'A';
                    try
                    {
                        for (int i = 0; i < 16; i++) cliente.Write(datos, 0, datos.Length);
                    }
                    catch (IOException)
                    {
                        // Expected: the server stops listening to a request that never ends.
                    }
                }

                Assert.Equal("eco hola", ClienteTuberia.Pedir(nombre, "hola", 5000));
            }
        }

        [Fact]
        public void LaRespuestaSigueAhiAunqueElClienteTardeEnLeerla()
        {
            string nombre = NombreUnico();
            using (new ServidorTuberia(nombre, peticion => "eco " + peticion))
            using (var cliente = new NamedPipeClientStream(".", nombre, PipeDirection.InOut))
            {
                cliente.Connect(2000);
                byte[] peticion = Encoding.UTF8.GetBytes("lento\n");
                cliente.Write(peticion, 0, peticion.Length);

                // By now the server has answered and closed its end of this connection.
                Thread.Sleep(700);

                using (var lector = new StreamReader(cliente, Encoding.UTF8))
                {
                    Assert.Equal("eco lento", lector.ReadLine());
                }
            }
        }

        [Fact]
        public void UnClienteQueNoLeeSuRespuestaNoRetieneAlServidor()
        {
            string nombre = NombreUnico();
            using (new ServidorTuberia(nombre, peticion => "eco " + peticion))
            {
                using (var sordo = new NamedPipeClientStream(".", nombre, PipeDirection.InOut))
                {
                    sordo.Connect(2000);
                    byte[] peticion = Encoding.UTF8.GetBytes("nadie lee esto\n");
                    sordo.Write(peticion, 0, peticion.Length);

                    var reloj = System.Diagnostics.Stopwatch.StartNew();
                    Assert.Equal("eco hola", ClienteTuberia.Pedir(nombre, "hola", 5000));
                    Assert.True(reloj.ElapsedMilliseconds < 1000, "tardo " + reloj.ElapsedMilliseconds + " ms");
                }
            }
        }

        [Fact]
        public void UnaPeticionDemasiadoLargaRecibeError()
        {
            string nombre = NombreUnico();
            using (new ServidorTuberia(nombre, peticion => "eco " + peticion))
            {
                // Repeated because the bug this guards against was a race: the server answered
                // while the client was still sending, and the client saw a broken pipe.
                for (int i = 0; i < 20; i++)
                {
                    string respuesta = ClienteTuberia.Pedir(nombre, new string('x', 3000 + i * 400), 5000);
                    Assert.StartsWith("error", respuesta);
                }
                Assert.Equal("eco hola", ClienteTuberia.Pedir(nombre, "hola", 5000));
            }
        }
    }
}
