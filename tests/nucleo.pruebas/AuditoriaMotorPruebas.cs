using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class AuditoriaMotorPruebas
    {
        sealed class Equipo : IEquipo
        {
            public Lectura Muestra = new Lectura { Cpu = 50f, Gpu = 45f };
            public float? PwmCpu;
            public float? PwmGpu;
            public Action AlLeer;
            public Action<float?> AntesDeEscribirCpu;
            public Action<float?> AntesDeEscribirGpu;

            public Lectura Leer()
            {
                AlLeer?.Invoke();
                return Muestra;
            }

            public void Ventiladores(float? porcentaje)
            {
                AntesDeEscribirCpu?.Invoke(porcentaje);
                PwmCpu = porcentaje;
            }

            public void Grafica(float? porcentaje)
            {
                AntesDeEscribirGpu?.Invoke(porcentaje);
                PwmGpu = porcentaje;
            }
        }

        // En estas pruebas el archivo es secundario. Un directorio existente nunca
        // puede abrirse como archivo de ajustes, tampoco si se ejecuta como administrador.
        static Ajustes Opciones(string grafica = "sola")
        {
            return new Ajustes { Grafica = grafica, Ruta = AppDomain.CurrentDomain.BaseDirectory };
        }

        [Fact]
        public void ReintentaDevolverLaCpuTrasUnFalloTransitorio()
        {
            var equipo = new Equipo();
            var motor = new Motor(equipo, Opciones(), null);
            motor.Paso();
            Assert.Equal(15f, equipo.PwmCpu.Value);
            equipo.Muestra.Cpu = null;
            bool falloPendiente = true;
            equipo.AntesDeEscribirCpu = porcentaje =>
            {
                if (!porcentaje.HasValue && falloPendiente)
                {
                    falloPendiente = false;
                    throw new IOException("Primer intento de devolución");
                }
            };
            for (int i = 0; i < Regulador.FallosTolerados + 2; i++) motor.Paso();
            Assert.False(falloPendiente);
            Assert.Null(equipo.PwmCpu);
        }

        [Fact]
        public void ReintentaDevolverLaGraficaEnSola()
        {
            using (var archivo = new ArchivoDeAuditoria())
            {
                var equipo = new Equipo();
                var motor = new Motor(equipo, new Ajustes { Grafica = "60", Ruta = archivo.Ruta }, null);
                motor.Paso();
                Assert.Equal(60f, equipo.PwmGpu.Value);
                Assert.Equal("ok", motor.Atender("grafica sola"));
                bool falloPendiente = true;
                equipo.AntesDeEscribirGpu = porcentaje =>
                {
                    if (!porcentaje.HasValue && falloPendiente)
                    {
                        falloPendiente = false;
                        throw new IOException("Primer intento de devolución");
                    }
                };
                motor.Paso();
                motor.Paso();
                motor.Soltar();
                Assert.False(falloPendiente);
                Assert.Null(equipo.PwmGpu);
            }
        }

        [Fact]
        public void UnNucleoInvalidoNoOcultaOtroA79Grados()
        {
            var equipo = new Equipo();
            var motor = new Motor(equipo, Opciones(), null);
            motor.Paso();
            // EquipoReal conserva estos dos valores y calcula Cpu como su máximo.
            equipo.Muestra = new Lectura { Cpu = 150f, Nucleos = new[] { ("CPU Core #1", 150f), ("CPU Core #2", 79f) } };
            motor.Paso();
            Assert.Equal(100f, equipo.PwmCpu);
            Assert.True(motor.EstadoActual.Seguridad);
        }

        [Fact]
        public void UnNucleoCalienteQueDesapareceNoAutorizaBajarAlMinimo()
        {
            var equipo = new Equipo();
            equipo.Muestra = new Lectura { Cpu = 79f, Nucleos = new[] { ("CPU Core #1", 50f), ("CPU Core #2", 79f) } };
            var motor = new Motor(equipo, Opciones(), null);
            motor.Paso();
            Assert.Equal(100f, equipo.PwmCpu);
            // El adaptador omite la entrada del sensor que deja de dar datos.
            equipo.Muestra = new Lectura { Cpu = 50f, Nucleos = new[] { ("CPU Core #1", 50f) } };
            for (int i = 0; i < 100; i++) motor.Paso();
            Assert.True(equipo.PwmCpu == null || equipo.PwmCpu > 15f,
                "El núcleo que dio 79 °C sigue sin lectura y la CPU ha llegado al 15 %.");
        }

        [Fact]
        public void PideCienAntesDeEsperarAlRegistro()
        {
            using (var registrando = new ManualResetEventSlim())
            using (var liberar = new ManualResetEventSlim())
            using (var escrito = new ManualResetEventSlim())
            {
                var equipo = new Equipo();
                var motor = new Motor(equipo, Opciones(), mensaje =>
                {
                    if (mensaje.StartsWith("Seguridad activada", StringComparison.Ordinal))
                    {
                        registrando.Set();
                        liberar.Wait();
                    }
                });
                motor.Paso();
                Assert.Equal(15f, equipo.PwmCpu);
                equipo.AntesDeEscribirCpu = porcentaje => { if (porcentaje == 100f) escrito.Set(); };
                equipo.Muestra.Cpu = 76f;
                var paso = Task.Factory.StartNew(motor.Paso, TaskCreationOptions.LongRunning);
                try
                {
                    // Permite tanto guardar el registro después de escribir como enviarlo a otro hilo.
                    Assert.True(WaitHandle.WaitAny(new[] { escrito.WaitHandle, registrando.WaitHandle }, 5000)
                        != WaitHandle.WaitTimeout);
                    Assert.True(escrito.Wait(1000), "El registro ha retenido la orden del 100 %.");
                }
                finally
                {
                    liberar.Set();
                    paso.GetAwaiter().GetResult();
                }
            }
        }

        [Fact]
        public void UnaEscrituraRechazadaNoConfirmaControl()
        {
            var equipo = new Equipo();
            equipo.AntesDeEscribirCpu = _ => throw new IOException("Control no disponible");
            equipo.Muestra.Cpu = 78f;
            var motor = new Motor(equipo, Opciones(), null);
            motor.Paso();
            Assert.Null(equipo.PwmCpu);
            Assert.False(Estado.DeTexto(motor.Atender("estado")).Control);
        }

        [Fact]
        public void ElArranqueConCeroNoPublicaTemperaturaValida()
        {
            var equipo = new Equipo();
            equipo.Muestra.Cpu = 0f;
            var motor = new Motor(equipo, Opciones(), null);
            motor.Paso();
            Assert.Null(motor.EstadoActual.Cpu);
        }

        [Fact]
        public void PerderElSensorGpuNoReduceLaProteccion()
        {
            var equipo = new Equipo();
            equipo.Muestra.Gpu = 85f;
            var motor = new Motor(equipo, Opciones("60"), null);
            motor.Paso();
            Assert.Equal(100f, equipo.PwmGpu.Value);
            equipo.Muestra.Gpu = null;
            motor.Paso();
            Assert.True(equipo.PwmGpu == null || equipo.PwmGpu == 100f,
                "Con el sensor perdido se ordenó " + equipo.PwmGpu + " %.");
        }

        [Fact]
        public void UnaLecturaRetenidaNoImpideConsultarElEstado()
        {
            using (var leyendo = new ManualResetEventSlim())
            using (var liberar = new ManualResetEventSlim())
            using (var consultando = new ManualResetEventSlim())
            {
                var equipo = new Equipo();
                var motor = new Motor(equipo, Opciones(), null);
                motor.Paso();
                equipo.AlLeer = () => { leyendo.Set(); liberar.Wait(); };
                Task paso = Task.Factory.StartNew(motor.Paso, TaskCreationOptions.LongRunning);
                Task<string> consulta = null;
                try
                {
                    Assert.True(leyendo.Wait(5000));
                    consulta = Task.Factory.StartNew(() =>
                    {
                        consultando.Set();
                        return motor.Atender("estado");
                    }, TaskCreationOptions.LongRunning);
                    Assert.True(consultando.Wait(5000));
                    Assert.True(consulta.Wait(1000), "El diagnóstico sigue esperando al sensor.");
                }
                finally
                {
                    liberar.Set();
                    paso.GetAwaiter().GetResult();
                    consulta?.GetAwaiter().GetResult();
                }
            }
        }

        [Fact]
        public void UnEstadoYaEntregadoConservaElModoDeSuMuestra()
        {
            using (var archivo = new ArchivoDeAuditoria())
            {
                var motor = new Motor(new Equipo(), new Ajustes { Ruta = archivo.Ruta }, null);
                motor.Paso();
                var primeraMuestra = motor.EstadoActual;
                Assert.Equal("ok", motor.Atender("modo turbo"));
                Assert.Equal("automatico", primeraMuestra.Modo);
                Assert.Equal(15f, primeraMuestra.Pedido);
            }
        }

        [Fact]
        public void CambiarDeTurboANocheRespetaLaBajadaPorSegundo()
        {
            var regulador = new Regulador();
            Assert.Equal(100f, regulador.Paso(Modo.Turbo, 60f));
            Assert.InRange(regulador.Paso(Modo.Noche, 60f).Value, 99f, 100f);
        }

        [Fact]
        public void TodosLosNucleosInvalidosCuentanComoFalloDeLectura()
        {
            var equipo = new Equipo();
            var motor = new Motor(equipo, Opciones(), null);
            motor.Paso();
            equipo.Muestra.Nucleos = new[] { ("CPU Core #1", float.NaN), ("CPU Core #2", float.PositiveInfinity),
                ("CPU Core #3", 150f), ("CPU Core #4", 0f) };
            for (int i = 1; i < Regulador.FallosTolerados; i++)
            {
                motor.Paso();
                Assert.Null(motor.EstadoActual.Cpu);
                Assert.Equal(15f, equipo.PwmCpu);
            }
            motor.Paso();
            Assert.Null(equipo.PwmCpu);
            Assert.False(motor.EstadoActual.Control);
        }

        [Fact]
        public void SoltarReintentaSoloLasDevolucionesPendientesYAvisaUnaVez()
        {
            var equipo = new Equipo();
            var registros = new List<string>();
            var motor = new Motor(equipo, Opciones("60"), registros.Add);
            motor.Paso();
            int intentosCpu = 0;
            bool graficaDisponible = false;
            equipo.AntesDeEscribirCpu = porcentaje =>
            {
                if (!porcentaje.HasValue && ++intentosCpu <= 2) throw new IOException("CPU ocupada");
            };
            equipo.AntesDeEscribirGpu = porcentaje =>
            {
                if (!porcentaje.HasValue && !graficaDisponible) throw new IOException("GPU ocupada");
            };

            motor.Soltar();
            Assert.Null(equipo.PwmCpu);
            Assert.Equal(60f, equipo.PwmGpu);
            graficaDisponible = true;
            motor.Paso();
            Assert.Null(equipo.PwmGpu);
            motor.Soltar();
            Assert.Null(equipo.PwmCpu);
            Assert.Equal(3, intentosCpu);
            Assert.Single(registros, m => m == "Error al devolver ventiladores: CPU ocupada");
            Assert.Single(registros, m => m == "Devolucion de ventiladores recuperada");
            Assert.Single(registros, m => m == "Error al devolver grafica: GPU ocupada");
            Assert.Single(registros, m => m == "Devolucion de grafica recuperada");
        }
    }
}
