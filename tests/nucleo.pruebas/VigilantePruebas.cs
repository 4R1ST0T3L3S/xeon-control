using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class VigilantePruebas
    {
        [Fact]
        public void NueveTicsSinPasoNoAvisan()
        {
            var vigilante = new Vigilante();
            for (int i = 0; i < 9; i++) Assert.False(vigilante.Tic());
        }

        [Fact]
        public void DiezTicsSinPasoAvisan()
        {
            var vigilante = new Vigilante();
            for (int i = 0; i < 9; i++) vigilante.Tic();
            Assert.True(vigilante.Tic());
        }

        [Fact]
        public void UnPasoCompletadoReiniciaLaCuenta()
        {
            var vigilante = new Vigilante();
            for (int i = 0; i < 9; i++) vigilante.Tic();
            vigilante.PasoCompletado();
            for (int i = 0; i < 9; i++) Assert.False(vigilante.Tic());
            Assert.True(vigilante.Tic());
        }
    }
}
