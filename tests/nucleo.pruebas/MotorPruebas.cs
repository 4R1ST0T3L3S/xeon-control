using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class MotorPruebas
    {
        sealed class EquipoFalso : IEquipo
        {
            public Lectura SiguienteLectura { get; set; } = new Lectura { Cpu = 50f, Gpu = 45f };
            public bool LanzarAlLeer { get; set; }
            public bool RechazarAjustes { get; set; }
            public bool RechazarDevolucionGrafica { get; set; }
            public List<float?> LlamadasVentiladores { get; } = new List<float?>();
            public List<float?> LlamadasGrafica { get; } = new List<float?>();

            public Lectura Leer()
            {
                if (LanzarAlLeer) throw new InvalidOperationException("Fallo simulado de sensor");
                return SiguienteLectura;
            }

            public void Ventiladores(float? porcentaje)
            {
                LlamadasVentiladores.Add(porcentaje);
                if (RechazarAjustes && porcentaje.HasValue) throw new IOException("CPU ocupada");
            }

            public void Grafica(float? porcentaje)
            {
                LlamadasGrafica.Add(porcentaje);
                if (RechazarAjustes && porcentaje.HasValue) throw new IOException("GPU ocupada");
                if (RechazarDevolucionGrafica && !porcentaje.HasValue) throw new IOException("GPU ocupada");
            }
        }

        static Ajustes CrearAjustesTemporales(out string carpeta, out string ruta)
        {
            carpeta = Path.Combine(Path.GetTempPath(), "XeonControlMotor_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(carpeta);
            ruta = Path.Combine(carpeta, "ajustes.txt");
            return Ajustes.Cargar(ruta);
        }

        [Fact]
        public void PasoInicialYFallosConsecutivosDevuelvenVentiladoresUnaSolaVez()
        {
            Ajustes ajustes = CrearAjustesTemporales(out string carpeta, out _);
            try
            {
                var equipo = new EquipoFalso();
                var registros = new List<string>();
                var motor = new Motor(equipo, ajustes, registros.Add);

                // (1) First Paso at 50 C in automatico calls Ventiladores(15).
                motor.Paso();
                Assert.Single(equipo.LlamadasVentiladores);
                Assert.Equal(15f, equipo.LlamadasVentiladores[0].Value, 2);

                // (2) Three failed readings produce exactly one Ventiladores(null) on the third, and a fourth produces none.
                equipo.LlamadasVentiladores.Clear();
                equipo.SiguienteLectura = new Lectura { Cpu = null };

                motor.Paso();
                Assert.Single(equipo.LlamadasVentiladores);
                Assert.Equal(15f, equipo.LlamadasVentiladores[0].Value, 2);

                motor.Paso();
                Assert.Equal(2, equipo.LlamadasVentiladores.Count);
                Assert.Equal(15f, equipo.LlamadasVentiladores[1].Value, 2);

                motor.Paso();
                Assert.Equal(3, equipo.LlamadasVentiladores.Count);
                Assert.Null(equipo.LlamadasVentiladores[2]);

                motor.Paso();
                Assert.Equal(3, equipo.LlamadasVentiladores.Count);
            }
            finally
            {
                Directory.Delete(carpeta, true);
            }
        }

        [Fact]
        public void AtenderCambioDeModoGuardaAjustesYRechazaPeticionesInvalidas()
        {
            Ajustes ajustes = CrearAjustesTemporales(out string carpeta, out string ruta);
            try
            {
                var equipo = new EquipoFalso();
                var motor = new Motor(equipo, ajustes, _ => { });

                // (3) Atender("modo noche") returns ok, next Paso at 50 C calls Ventiladores(10), and file contains modo=noche.
                Assert.Equal("ok", motor.Atender("modo noche"));
                motor.Paso();
                Assert.Single(equipo.LlamadasVentiladores);
                Assert.Equal(10f, equipo.LlamadasVentiladores[0].Value, 2);
                Assert.Contains("modo=noche", File.ReadAllText(ruta));

                // (4) Atender("modo raro") and Atender("baila") start with error.
                Assert.StartsWith("error", motor.Atender("modo raro"));
                Assert.StartsWith("error", motor.Atender("baila"));
            }
            finally
            {
                Directory.Delete(carpeta, true);
            }
        }

        [Fact]
        public void ControlDeGraficaSeguridadYSola()
        {
            Ajustes ajustes = CrearAjustesTemporales(out string carpeta, out _);
            try
            {
                var equipo = new EquipoFalso();
                var motor = new Motor(equipo, ajustes, _ => { });

                // (5) grafica 80 -> Grafica(80); card at 85 C -> Grafica(100); grafica sola -> Grafica(null) once, then none.
                Assert.Equal("ok", motor.Atender("grafica 80"));
                motor.Paso();
                Assert.Single(equipo.LlamadasGrafica);
                Assert.Equal(80f, equipo.LlamadasGrafica[0].Value, 2);

                equipo.SiguienteLectura = new Lectura { Cpu = 50f, Gpu = 85f };
                motor.Paso();
                Assert.Equal(2, equipo.LlamadasGrafica.Count);
                Assert.Equal(100f, equipo.LlamadasGrafica[1].Value, 2);

                Assert.Equal("ok", motor.Atender("grafica sola"));
                motor.Paso();
                Assert.Equal(3, equipo.LlamadasGrafica.Count);
                Assert.Null(equipo.LlamadasGrafica[2]);

                motor.Paso();
                Assert.Equal(3, equipo.LlamadasGrafica.Count);
            }
            finally
            {
                Directory.Delete(carpeta, true);
            }
        }

        [Fact]
        public void MotorEnSolaNuncaTocaGraficaNiAlSoltar()
        {
            Ajustes ajustes = CrearAjustesTemporales(out string carpeta, out _);
            try
            {
                var equipo = new EquipoFalso();
                var motor = new Motor(equipo, ajustes, _ => { });

                // (6) A new engine left on sola never calls Grafica, and Soltar() calls Ventiladores(null) and not Grafica.
                motor.Paso();
                Assert.Empty(equipo.LlamadasGrafica);

                equipo.LlamadasVentiladores.Clear();
                motor.Soltar();
                Assert.Single(equipo.LlamadasVentiladores);
                Assert.Null(equipo.LlamadasVentiladores[0]);
                Assert.Empty(equipo.LlamadasGrafica);

                // A tick that arrives after Soltar() must not take the fans back from the board.
                motor.Paso();
                Assert.Single(equipo.LlamadasVentiladores);
            }
            finally
            {
                Directory.Delete(carpeta, true);
            }
        }

        [Fact]
        public void EstadoReflejaLecturasYExcepcionAlLeerCuentaComoFallo()
        {
            Ajustes ajustes = CrearAjustesTemporales(out string carpeta, out _);
            try
            {
                var equipo = new EquipoFalso
                {
                    SiguienteLectura = new Lectura
                    {
                        Cpu = 55f,
                        Nucleos = new[] { ("CPU Core #1", 55f), ("CPU Core #2", 53f) },
                        Uso = 12f,
                        Ventilador = 28f,
                        Rpm = 1400f,
                        Gpu = 44f,
                        GpuUso = 5f,
                        GpuVentilador = 23f,
                        GpuRpm = 1050f,
                    },
                };
                var motor = new Motor(equipo, ajustes, _ => { });
                motor.Paso();

                // (7) Atender("estado") parses with Estado.DeTexto and shows the mode, control=1 and the fake readings.
                Estado estado = Estado.DeTexto(motor.Atender("estado"));
                Assert.Equal("automatico", estado.Modo);
                Assert.True(estado.Control);
                Assert.Equal(55f, estado.Cpu.Value, 1);
                Assert.Equal(new[] { 55f, 53f }, estado.Nucleos);
                Assert.Equal(1400f, estado.Rpm.Value, 1);
                Assert.Equal(44f, estado.Gpu.Value, 1);

                // (8) A Leer() that throws counts as a failed reading.
                equipo.LlamadasVentiladores.Clear();
                equipo.LanzarAlLeer = true;
                motor.Paso();
                motor.Paso();
                motor.Paso();

                Assert.Equal(3, equipo.LlamadasVentiladores.Count);
                Assert.Null(equipo.LlamadasVentiladores[2]);
                Assert.False(Estado.DeTexto(motor.Atender("estado")).Control);
            }
            finally
            {
                Directory.Delete(carpeta, true);
            }
        }

        [Fact]
        public void RetienePorNombreHastaTreintaSegundosDesdeElUltimoValorValido()
        {
            var equipo = new EquipoFalso();
            TimeSpan ahora = TimeSpan.Zero;
            var motor = new Motor(equipo, new Ajustes(), null, false, null, () => ahora);
            equipo.SiguienteLectura.Nucleos = new[] { ("CPU Core #10", 79f), ("CPU Core #2", 50f), ("CPU Core #10", 57f) };
            motor.Paso();
            Assert.Equal(100f, motor.EstadoActual.Pedido);

            ahora = TimeSpan.FromSeconds(15);
            equipo.SiguienteLectura.Nucleos = new[] { ("CPU Core #2", 51f), ("CPU Core #10", float.NaN) };
            motor.Paso();
            Assert.Equal(79f, motor.EstadoActual.Cpu);
            Assert.Equal(new[] { 51f, 79f }, motor.EstadoActual.Nucleos);
            Assert.Equal(100f, equipo.LlamadasVentiladores[1]);

            ahora = TimeSpan.FromSeconds(30);
            equipo.SiguienteLectura.Nucleos = new[] { ("CPU Core #2", 52f) };
            motor.Paso();
            Assert.Equal(79f, motor.EstadoActual.Cpu);
            Assert.Contains(79f, motor.EstadoActual.Nucleos);
            Assert.Equal(100f, equipo.LlamadasVentiladores[2]);

            ahora += TimeSpan.FromTicks(1);
            motor.Paso();
            Assert.Equal(52f, motor.EstadoActual.Cpu);
            Assert.Equal(new[] { 52f }, motor.EstadoActual.Nucleos);
            Assert.Equal(99f, equipo.LlamadasVentiladores[3]);
        }

        [Fact]
        public void TodosLosNucleosAusentesCuentanComoFalloAunqueHayaValoresRetenidos()
        {
            var equipo = new EquipoFalso();
            var motor = new Motor(equipo, new Ajustes(), null);
            equipo.SiguienteLectura.Nucleos = new[] { ("CPU Core #1", 50f), ("CPU Core #2", 79f) };
            motor.Paso();
            equipo.SiguienteLectura.Nucleos = Array.Empty<(string, float)>();
            for (int i = 0; i < Regulador.FallosTolerados; i++)
            {
                motor.Paso();
                Assert.Null(motor.EstadoActual.Cpu);
                Assert.Empty(motor.EstadoActual.Nucleos);
            }
            Assert.Null(equipo.LlamadasVentiladores[Regulador.FallosTolerados]);
            Assert.False(motor.EstadoActual.Control);

            equipo.SiguienteLectura.Nucleos = new[] { ("CPU Core #1", 51f) };
            motor.Paso();
            Assert.Equal(79f, motor.EstadoActual.Cpu);
            Assert.Equal(100f, motor.EstadoActual.Pedido);
        }

        [Theory]
        [InlineData("60", 60f)]
        [InlineData("80", 80f)]
        [InlineData("100", 100f)]
        public void GraficaSinLecturaCedeTrasTreintaSegundosYRecuperaElPorcentajeFijo(string opcion, float porcentaje)
        {
            var equipo = new EquipoFalso();
            var avisos = new List<string>();
            TimeSpan ahora = TimeSpan.Zero;
            var motor = new Motor(equipo, new Ajustes { Grafica = opcion }, avisos.Add, false, null, () => ahora);
            equipo.SiguienteLectura.Gpu = 84f;
            motor.Paso();

            ahora = TimeSpan.FromSeconds(1);
            equipo.SiguienteLectura.Gpu = null;
            motor.Paso();
            ahora += TimeSpan.FromSeconds(30);
            equipo.SiguienteLectura.Gpu = float.NaN;
            motor.Paso();
            Assert.Equal(new float?[] { 100f, 100f, 100f }, equipo.LlamadasGrafica);

            ahora += TimeSpan.FromTicks(1);
            motor.Paso();
            motor.Paso();
            Assert.Equal(new float?[] { 100f, 100f, 100f, null }, equipo.LlamadasGrafica);
            Assert.Single(avisos, m => m.StartsWith("Lectura de grafica perdida"));

            equipo.SiguienteLectura.Gpu = 85f;
            motor.Paso();
            Assert.Equal(100f, equipo.LlamadasGrafica[4]);
            equipo.SiguienteLectura.Gpu = 83f;
            motor.Paso();
            Assert.Equal(porcentaje, equipo.LlamadasGrafica[5]);
            Assert.Single(avisos, m => m.StartsWith("Lectura de grafica recuperada"));
        }

        [Fact]
        public void GraficaSinLecturaDesdeElArranqueReintentaUnaDevolucionRechazada()
        {
            var equipo = new EquipoFalso();
            var avisos = new List<string>();
            TimeSpan ahora = TimeSpan.Zero;
            var motor = new Motor(equipo, new Ajustes { Grafica = "60" }, avisos.Add, false, null, () => ahora);
            equipo.SiguienteLectura.Gpu = null;
            motor.Paso();
            ahora = TimeSpan.FromSeconds(31);
            equipo.RechazarDevolucionGrafica = true;
            motor.Paso();
            equipo.RechazarDevolucionGrafica = false;
            motor.Paso();
            motor.Paso();
            equipo.SiguienteLectura.Gpu = 50f;
            motor.Paso();
            Assert.Equal(new float?[] { 60f, null, null, 60f }, equipo.LlamadasGrafica);
            Assert.Single(avisos, m => m.StartsWith("Lectura de grafica perdida"));
            Assert.Single(avisos, m => m == "Error al devolver grafica: GPU ocupada");
            Assert.Single(avisos, m => m == "Devolucion de grafica recuperada");
            Assert.Single(avisos, m => m.StartsWith("Lectura de grafica recuperada"));
        }

        [Fact]
        public void EscrituraRechazadaTrasUnExitoReintentaYAvisaSoloEnLasTransiciones()
        {
            var equipo = new EquipoFalso();
            var avisos = new List<string>();
            var motor = new Motor(equipo, new Ajustes { Grafica = "60" }, avisos.Add);
            motor.Paso();
            Assert.True(motor.EstadoActual.Control);
            equipo.RechazarAjustes = true;
            motor.Paso();
            motor.Paso();
            Assert.False(motor.EstadoActual.Control);
            equipo.RechazarAjustes = false;
            motor.Paso();
            Assert.True(motor.EstadoActual.Control);
            motor.Paso();

            Assert.Equal(5, equipo.LlamadasVentiladores.Count);
            Assert.Equal(5, equipo.LlamadasGrafica.Count);
            Assert.Single(avisos, m => m == "Error al ajustar ventiladores: CPU ocupada");
            Assert.Single(avisos, m => m == "Ajuste de ventiladores recuperado");
            Assert.Single(avisos, m => m == "Error al ajustar grafica: GPU ocupada");
            Assert.Single(avisos, m => m == "Ajuste de grafica recuperado");
        }

        sealed class LucesFalsas : ILuces
        {
            public bool Resultado { get; set; } = true;
            public List<bool> Llamadas { get; } = new List<bool>();

            public bool Aplicar(bool encendidas)
            {
                Llamadas.Add(encendidas);
                return Resultado;
            }
        }

        [Fact]
        public void AtenderLucesYEstadoConOSinGestor()
        {
            Ajustes ajustes = CrearAjustesTemporales(out string carpeta, out string ruta);
            try
            {
                var equipo = new EquipoFalso();

                // Without a lights manager, valid requests report missing controller and estado has Luces=null.
                var motorSinLuces = new Motor(equipo, ajustes, _ => { });
                Assert.Equal("error no se encuentra el controlador de luces", motorSinLuces.Atender("luces si"));
                Assert.Equal("error opcion de luces desconocida: quizas", motorSinLuces.Atender("luces quizas"));
                Assert.Null(Estado.DeTexto(motorSinLuces.Atender("estado")).Luces);

                // With a lights manager, luces si / luces no apply, persist, and update estado.
                var luces = new LucesFalsas { Resultado = true };
                var gestor = new GestorLuces(luces, ajustes, _ => { });
                var motorConLuces = new Motor(equipo, ajustes, _ => { }, soloLectura: false, luces: gestor);

                Assert.Null(Estado.DeTexto(motorConLuces.Atender("estado")).Luces);

                Assert.Equal("ok", motorConLuces.Atender("luces no"));
                Assert.Equal(false, Estado.DeTexto(motorConLuces.Atender("estado")).Luces);
                Assert.Contains("luces=0", File.ReadAllText(ruta));

                Assert.Equal("ok", motorConLuces.Atender("luces si"));
                motorConLuces.Paso();
                Assert.Equal(true, Estado.DeTexto(motorConLuces.Atender("estado")).Luces);
                Assert.Contains("luces=1", File.ReadAllText(ruta));

                Assert.Equal("error opcion de luces desconocida: quizas", motorConLuces.Atender("luces quizas"));
                Assert.Equal(new[] { false, true }, luces.Llamadas);
            }
            finally
            {
                Directory.Delete(carpeta, true);
            }
        }
    }
}
