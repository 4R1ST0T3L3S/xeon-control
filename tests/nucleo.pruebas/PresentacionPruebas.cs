using XeonControl.Nucleo;
using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class PresentacionPruebas
    {
        [Fact]
        public void ModosTienenNombreYDescripcion()
        {
            Assert.Equal("Automático", Modo.Automatico.Nombre);
            Assert.Equal("Se regula solo según la temperatura.", Modo.Automatico.Descripcion);

            Assert.Equal("Noche", Modo.Noche.Nombre);
            Assert.Equal("Mínimo ruido.", Modo.Noche.Descripcion);

            Assert.Equal("Silencioso", Modo.Silencioso.Nombre);
            Assert.Equal("Bajo, para trabajar o ver series.", Modo.Silencioso.Descripcion);

            Assert.Equal("Normal", Modo.Normal.Nombre);
            Assert.Equal("Tu 45 % de siempre.", Modo.Normal.Descripcion);

            Assert.Equal("Rendimiento", Modo.Rendimiento.Nombre);
            Assert.Equal("Renders y trabajo pesado.", Modo.Rendimiento.Descripcion);

            Assert.Equal("Turbo", Modo.Turbo.Nombre);
            Assert.Equal("Todo al 100 %, ruidoso.", Modo.Turbo.Descripcion);
        }

        [Fact]
        public void EvaluaEstadoTermicoContraLimite()
        {
            Assert.Equal(EstadoTermico.Nominal, Presentacion.EvaluarEstadoTermico(64.9f, Presentacion.LimiteCpu));
            Assert.Equal("Nominal", Presentacion.TextoEstadoTermico(64.9f, Presentacion.LimiteCpu));

            Assert.Equal(EstadoTermico.Precaucion, Presentacion.EvaluarEstadoTermico(65f, Presentacion.LimiteCpu));
            Assert.Equal("Precaución", Presentacion.TextoEstadoTermico(65f, Presentacion.LimiteCpu));

            Assert.Equal(EstadoTermico.Limite, Presentacion.EvaluarEstadoTermico(75f, Presentacion.LimiteCpu));
            Assert.Equal("Límite", Presentacion.TextoEstadoTermico(75f, Presentacion.LimiteCpu));

            Assert.Equal(EstadoTermico.Nominal, Presentacion.EvaluarEstadoTermico(68.9f, Presentacion.LimiteGrafica));
            Assert.Equal("Nominal", Presentacion.TextoEstadoTermico(68.9f, Presentacion.LimiteGrafica));

            Assert.Equal(EstadoTermico.Precaucion, Presentacion.EvaluarEstadoTermico(69f, Presentacion.LimiteGrafica));
            Assert.Equal("Precaución", Presentacion.TextoEstadoTermico(69f, Presentacion.LimiteGrafica));

            Assert.Equal(EstadoTermico.Limite, Presentacion.EvaluarEstadoTermico(79f, Presentacion.LimiteGrafica));
            Assert.Equal("Límite", Presentacion.TextoEstadoTermico(79f, Presentacion.LimiteGrafica));
        }

        [Fact]
        public void FormateaMargenTermico()
        {
            Assert.Equal("9°", Presentacion.TextoMargen(71f, Presentacion.LimiteCpu));
            Assert.Equal("0°", Presentacion.TextoMargen(82f, Presentacion.LimiteCpu));
            Assert.Equal("44°", Presentacion.TextoMargen(40f, Presentacion.LimiteGrafica));
            Assert.Equal("9°", Presentacion.TextoMargen(71.4f, Presentacion.LimiteCpu));
        }

        [Fact]
        public void FormateaTextoCurvaDeModo()
        {
            Assert.Equal("15 % hasta 52° · 100 % a 72°", Presentacion.TextoCurva(Modo.Automatico));
            Assert.Equal("45 % hasta 62° · 100 % a 72°", Presentacion.TextoCurva(Modo.Normal));
            Assert.Equal("100 % fijo", Presentacion.TextoCurva(Modo.Turbo));
        }

        [Fact]
        public void FormateaNotaDeNucleoMasCaliente()
        {
            float[] nucleos = { 69, 67, 71, 66, 70, 68, 72, 67, 69, 65, 70, 66, 71, 68, 69, 67, 70, 66 };
            Assert.Equal(6, Presentacion.IndiceNucleoMasCaliente(nucleos));
            Assert.Equal("máx N07 72°", Presentacion.TextoNucleoMasCaliente(nucleos));

            float[] empate = { 70, 72, 72, 68 };
            Assert.Equal(1, Presentacion.IndiceNucleoMasCaliente(empate));
            Assert.Equal("máx N02 72°", Presentacion.TextoNucleoMasCaliente(empate));
        }

        [Fact]
        public void CalculaFraccionDeBarraDeNucleo()
        {
            Assert.Equal(0.04f, Presentacion.FraccionBarraNucleo(30f), 4);
            Assert.Equal(0.5f, Presentacion.FraccionBarraNucleo(55f), 4);
            Assert.Equal(1f, Presentacion.FraccionBarraNucleo(80f), 4);
            Assert.Equal(1f, Presentacion.FraccionBarraNucleo(90f), 4);
        }

        [Fact]
        public void FormateaVelocidadRpm()
        {
            Assert.Equal("3610 rpm", Presentacion.TextoRpm(3613f));
            Assert.Equal("1130 rpm", Presentacion.TextoRpm(1127.8f));
        }

        [Fact]
        public void FormateaRelojDeMision()
        {
            Assert.Equal("T+ 02:14:16", Presentacion.TextoReloj(8056));
            Assert.Equal("T+ 100:00:05", Presentacion.TextoReloj(360005));
        }

        [Fact]
        public void FormateaEstadoDeGrafica()
        {
            Assert.Equal("se regula sola", Presentacion.TextoEstadoGrafica("sola"));
            Assert.Equal("fija al 80 %", Presentacion.TextoEstadoGrafica("80"));
        }

        [Fact]
        public void FormateaLineaManual()
        {
            Assert.Equal("Manual", Presentacion.TituloManual(Modo.Automatico));
            Assert.Equal("Elige un modo para mandar tú.", Presentacion.DescripcionManual(Modo.Automatico));

            Assert.Equal("Normal", Presentacion.TituloManual(Modo.Normal));
            Assert.Equal("Tu 45 % de siempre.", Presentacion.DescripcionManual(Modo.Normal));
        }
    }
}
