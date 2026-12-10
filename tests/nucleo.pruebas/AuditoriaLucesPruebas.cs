using System;
using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class AuditoriaLucesPruebas
    {
        sealed class Luces : ILuces
        {
            public bool Disponible;
            public bool Aplicar(bool encendidas) => Disponible;
        }

        [Fact]
        public void ReintentaAunqueSeAtraseElReloj()
        {
            var luces = new Luces();
            var gestor = new GestorLuces(luces, new Ajustes(), null);
            var antes = new DateTime(2026, 11, 23, 10, 0, 0, DateTimeKind.Utc);
            gestor.Mantener(antes);
            luces.Disponible = true;
            var despuesDelCambio = antes.AddHours(-1);
            gestor.Mantener(despuesDelCambio);
            gestor.Mantener(despuesDelCambio.AddSeconds(35));
            Assert.Equal(true, gestor.Encendidas);
        }
    }
}
