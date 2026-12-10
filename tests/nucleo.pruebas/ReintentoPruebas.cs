using System;
using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class ReintentoPruebas
    {
        [Fact]
        public void PrimeraLlamadaEnCeroSegundosToca()
        {
            var reintento = new Reintento(TimeSpan.FromSeconds(30));
            Assert.True(reintento.Toca(TimeSpan.Zero));
        }

        [Fact]
        public void AntesDeTreintaSegundosNoToca()
        {
            var reintento = new Reintento(TimeSpan.FromSeconds(30));
            Assert.True(reintento.Toca(TimeSpan.Zero));
            Assert.False(reintento.Toca(TimeSpan.FromSeconds(29.9)));
        }

        [Fact]
        public void ALosTreintaSegundosVuelveATocar()
        {
            var reintento = new Reintento(TimeSpan.FromSeconds(30));
            Assert.True(reintento.Toca(TimeSpan.Zero));
            Assert.False(reintento.Toca(TimeSpan.FromSeconds(29.9)));
            Assert.True(reintento.Toca(TimeSpan.FromSeconds(30)));
        }

        [Fact]
        public void TrasTocarEnTreintaNoTocaEnCuarentaYCincoYSiEnSesenta()
        {
            var reintento = new Reintento(TimeSpan.FromSeconds(30));
            Assert.True(reintento.Toca(TimeSpan.Zero));
            Assert.True(reintento.Toca(TimeSpan.FromSeconds(30)));
            Assert.False(reintento.Toca(TimeSpan.FromSeconds(45)));
            Assert.True(reintento.Toca(TimeSpan.FromSeconds(60)));
        }
    }
}
