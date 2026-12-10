using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class MotorConcurrenciaPruebas
    {
        sealed class EquipoRetenido : IEquipo, IDisposable
        {
            readonly ManualResetEventSlim leyendo = new ManualResetEventSlim();
            readonly ManualResetEventSlim continuar = new ManualResetEventSlim();
            bool retener;
            Task paso;

            public float? PwmCpu, PwmGpu;
            public int Escrituras;

            public Lectura Leer()
            {
                if (retener)
                {
                    leyendo.Set();
                    continuar.Wait();
                }
                return new Lectura { Cpu = 50f, Gpu = 45f };
            }

            public void Ventiladores(float? porcentaje) { Escrituras++; PwmCpu = porcentaje; }
            public void Grafica(float? porcentaje) { Escrituras++; PwmGpu = porcentaje; }

            public void RetenerPaso(Motor motor)
            {
                retener = true;
                paso = Task.Factory.StartNew(motor.Paso, TaskCreationOptions.LongRunning);
                Assert.True(leyendo.Wait(5000));
            }

            public void CompletarPaso()
            {
                continuar.Set();
                paso?.GetAwaiter().GetResult();
            }

            public void Dispose()
            {
                CompletarPaso();
                leyendo.Dispose();
                continuar.Dispose();
            }
        }

        [Fact]
        public void CambiarModoYGraficaDuranteUnaLecturaRespondeYSeAplicaAlPasoSiguiente()
        {
            using (var archivo = new ArchivoDeAuditoria())
            using (var equipo = new EquipoRetenido())
            {
                var motor = new Motor(equipo, new Ajustes { Ruta = archivo.Ruta }, null);
                motor.Paso();
                Estado anterior = motor.EstadoActual;
                equipo.RetenerPaso(motor);
                var ordenes = Task.Factory.StartNew(() =>
                {
                    Assert.Equal("ok", motor.Atender("modo turbo"));
                    Assert.Equal("ok", motor.Atender("grafica 80"));
                    Assert.Equal("turbo", motor.EstadoActual.Modo);
                    Assert.Equal("80", Estado.DeTexto(motor.Atender("estado")).Grafica);
                }, TaskCreationOptions.LongRunning);
                try { Assert.True(ordenes.Wait(1000)); }
                finally
                {
                    equipo.CompletarPaso();
                    ordenes.GetAwaiter().GetResult();
                }
                Assert.Equal("automatico", anterior.Modo);
                Assert.Equal("sola", anterior.Grafica);
                Assert.Equal("turbo", motor.EstadoActual.Modo);
                Assert.Equal("80", motor.EstadoActual.Grafica);
                Assert.Equal(15f, equipo.PwmCpu);
                Assert.Null(equipo.PwmGpu);
                motor.Paso();
                Assert.Equal(25f, equipo.PwmCpu);
                Assert.Equal(80f, equipo.PwmGpu);
            }
        }

        [Fact]
        public void SoltarConUnPasoRetenidoEsperaDosSegundosYLoRegistra()
        {
            using (var equipo = new EquipoRetenido())
            {
                var registro = new ConcurrentQueue<string>();
                var motor = new Motor(equipo, new Ajustes(), registro.Enqueue);
                motor.Paso();
                int escrituras = equipo.Escrituras;
                equipo.RetenerPaso(motor);
                var soltar = Task.Factory.StartNew(() =>
                {
                    var reloj = Stopwatch.StartNew();
                    motor.Soltar();
                    return reloj.ElapsedMilliseconds;
                }, TaskCreationOptions.LongRunning);
                try
                {
                    Assert.True(soltar.Wait(5000));
                    Assert.InRange(soltar.Result, 1800L, 4000L);
                    Assert.Contains("El paso no ha terminado en 2 s. No se devuelve el control al equipo.", registro);
                    Assert.Equal(escrituras, equipo.Escrituras);
                }
                finally
                {
                    equipo.CompletarPaso();
                    soltar.GetAwaiter().GetResult();
                }
                Assert.Equal(escrituras, equipo.Escrituras);
                motor.Soltar();
                Assert.Null(equipo.PwmCpu);
            }
        }
    }
}
