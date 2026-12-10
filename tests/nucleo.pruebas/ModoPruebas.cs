using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class ModoPruebas
    {
        [Theory]
        [InlineData("automatico", 40f, 15f)]
        [InlineData("automatico", 52f, 15f)]
        [InlineData("automatico", 62f, 57.5f)]
        [InlineData("automatico", 72f, 100f)]
        [InlineData("automatico", 75f, 100f)]
        [InlineData("noche", 62f, 10f)]
        [InlineData("noche", 68f, 40f)]
        [InlineData("noche", 74f, 70f)]
        [InlineData("noche", 75.9f, 70f)]
        [InlineData("silencioso", 55f, 15f)]
        [InlineData("silencioso", 63.5f, 47.5f)]
        [InlineData("silencioso", 72f, 80f)]
        [InlineData("normal", 62f, 45f)]
        [InlineData("normal", 67f, 72.5f)]
        [InlineData("normal", 72f, 100f)]
        [InlineData("rendimiento", 55f, 60f)]
        [InlineData("rendimiento", 61.5f, 80f)]
        [InlineData("rendimiento", 68f, 100f)]
        [InlineData("turbo", 30f, 100f)]
        public void PorcentajeCalculaPuntosComprobados(string clave, float temperatura, float esperado)
        {
            Modo modo = Modo.Buscar(clave);
            Assert.NotNull(modo);
            Assert.Equal(esperado, modo.Porcentaje(temperatura), 2);
        }

        [Fact]
        public void BuscarDevuelveNuloSiNoExiste()
        {
            Assert.Null(Modo.Buscar("raro"));
            Assert.Null(Modo.Buscar(null));
            Assert.Equal(6, Modo.Todos.Count);
        }
    }
}
