using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class ReguladorPruebas
    {
        static void ComprobarSecuencia(Regulador regulador, Modo modo, float?[] lecturas, float?[] esperados)
        {
            Assert.Equal(lecturas.Length, esperados.Length);
            for (int i = 0; i < lecturas.Length; i++)
            {
                float? actual = regulador.Paso(modo, lecturas[i]);
                if (esperados[i].HasValue)
                {
                    Assert.True(actual.HasValue, $"Indice {i}: se esperaba {esperados[i]} pero fue null.");
                    Assert.Equal(esperados[i].Value, actual.Value, 2);
                }
                else
                {
                    Assert.Null(actual);
                }
            }
        }

        [Fact]
        public void SecuenciaA_IgnoraPicoDeUnSegundo()
        {
            var r = new Regulador();
            ComprobarSecuencia(
                r,
                Modo.Automatico,
                new float?[] { 50f, 50f, 50f, 64f, 50f },
                new float?[] { 15f, 15f, 15f, 15f, 15f });
        }

        [Fact]
        public void SecuenciaB_SubeTrasTresSegundosYBajaDespacio()
        {
            var r = new Regulador();
            ComprobarSecuencia(
                r,
                Modo.Automatico,
                new float?[] { 50f, 50f, 50f, 62f, 62f, 62f, 62f, 62f, 62f, 62f, 50f, 50f, 50f },
                new float?[] { 15f, 15f, 15f, 15f, 15f, 25f, 35f, 45f, 55f, 57.5f, 56.5f, 55.5f, 54.5f });
        }

        [Fact]
        public void SecuenciaC_HisteresisDeUnGrado()
        {
            var r = new Regulador();
            ComprobarSecuencia(
                r,
                Modo.Automatico,
                new float?[] { 60f, 60.5f, 60.5f, 60.5f, 61f, 61f, 61f },
                new float?[] { 49f, 49f, 49f, 49f, 49f, 49f, 53.25f });
        }

        [Fact]
        public void SecuenciaD_SeguridadAlInstante()
        {
            var r = new Regulador();
            Assert.Equal(10f, r.Paso(Modo.Noche, 60f).Value, 2);
            Assert.False(r.Seguridad);

            Assert.Equal(100f, r.Paso(Modo.Noche, 77f).Value, 2);
            Assert.True(r.Seguridad);

            Assert.Equal(99f, r.Paso(Modo.Noche, 60f).Value, 2);
            Assert.False(r.Seguridad);
        }

        [Fact]
        public void SecuenciaE_CambioDeModoConRampa()
        {
            var r = new Regulador();
            Assert.Equal(45f, r.Paso(Modo.Normal, 50f).Value, 2);
            Assert.Equal(44f, r.Paso(Modo.Noche, 50f).Value, 2);
        }

        [Fact]
        public void CambioDeModoLimitaLaSubidaYRespetaLaSeguridadYLaRecuperacion()
        {
            var r = new Regulador();
            Assert.Equal(10f, r.Paso(Modo.Noche, 50f));
            Assert.Equal(20f, r.Paso(Modo.Turbo, 50f));
            Assert.Equal(100f, r.Paso(Modo.Normal, 76f));
            for (int i = 0; i < Regulador.FallosTolerados; i++) r.Paso(Modo.Normal, null);
            Assert.Equal(10f, r.Paso(Modo.Noche, 50f));
        }

        [Fact]
        public void SecuenciaF_TresLecturasNulasSueltanControlYRecuperan()
        {
            var r = new Regulador();
            ComprobarSecuencia(
                r,
                Modo.Automatico,
                new float?[] { 50f, null, null, null, 50f },
                new float?[] { 15f, 15f, 15f, null, 15f });
        }

        [Fact]
        public void SecuenciaG_LecturasFueraDeRangoONaNCuentanComoFallo()
        {
            var r = new Regulador();
            ComprobarSecuencia(
                r,
                Modo.Automatico,
                new float?[] { 50f, 150f, float.NaN, -10f },
                new float?[] { 15f, 15f, 15f, null });
        }

        [Fact]
        public void SecuenciaH_TurboSiempreCien()
        {
            var r = new Regulador();
            Assert.Equal(100f, r.Paso(Modo.Turbo, 30f).Value, 2);
        }
    }
}
