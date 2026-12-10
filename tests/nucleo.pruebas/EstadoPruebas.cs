using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class EstadoPruebas
    {
        [Fact]
        public void IdaYVueltaConservaTodosLosCamposIncluidosVacios()
        {
            var original = new Estado
            {
                Modo = "silencioso",
                Grafica = "80",
                Control = true,
                Seguridad = true,
                Cpu = 64.5f,
                Nucleos = new[] { 64.5f, 62f, 59.5f },
                Uso = 48.2f,
                Pedido = null,
                Ventilador = 55f,
                Rpm = null,
                Gpu = 71f,
                GpuUso = 95f,
                GpuVentilador = 80f,
                GpuRpm = 2150f,
                Luces = true,
            };

            Estado copia = Estado.DeTexto(original.ATexto());

            Assert.Equal("silencioso", copia.Modo);
            Assert.Equal("80", copia.Grafica);
            Assert.True(copia.Control);
            Assert.True(copia.Seguridad);
            Assert.Equal(64.5f, copia.Cpu.Value, 1);
            Assert.Equal(new[] { 64.5f, 62f, 59.5f }, copia.Nucleos);
            Assert.Equal(48.2f, copia.Uso.Value, 1);
            Assert.Null(copia.Pedido);
            Assert.Equal(55f, copia.Ventilador.Value, 1);
            Assert.Null(copia.Rpm);
            Assert.Equal(71f, copia.Gpu.Value, 1);
            Assert.Equal(95f, copia.GpuUso.Value, 1);
            Assert.Equal(80f, copia.GpuVentilador.Value, 1);
            Assert.Equal(2150f, copia.GpuRpm.Value, 1);
            Assert.Equal(true, copia.Luces);

            var vacio = new Estado { Modo = "noche", Grafica = "sola" };
            Estado copiaVacia = Estado.DeTexto(vacio.ATexto());
            Assert.Equal("noche", copiaVacia.Modo);
            Assert.Equal("sola", copiaVacia.Grafica);
            Assert.False(copiaVacia.Control);
            Assert.False(copiaVacia.Seguridad);
            Assert.Null(copiaVacia.Cpu);
            Assert.Empty(copiaVacia.Nucleos);
            Assert.Null(copiaVacia.Pedido);
            Assert.Null(copiaVacia.Luces);

            var apagadas = new Estado { Luces = false };
            Assert.EndsWith(";luces=0", apagadas.ATexto());
            Assert.Equal(false, Estado.DeTexto(apagadas.ATexto()).Luces);
        }

        [Fact]
        public void EjemploDelEnunciadoEIgnoraClaveDesconocida()
        {
            const string ejemplo =
                "modo=automatico;grafica=sola;control=1;seguridad=0;cpu=56;nucleos=56,55.5,54;uso=6.1;pedido=32;ventilador=32;rpm=1560;gpu=46;gpuUso=22;gpuVentilador=23;gpuRpm=1099";

            Estado e = Estado.DeTexto(ejemplo + ";extra=999");

            Assert.Equal("automatico", e.Modo);
            Assert.Equal("sola", e.Grafica);
            Assert.True(e.Control);
            Assert.False(e.Seguridad);
            Assert.Equal(56f, e.Cpu.Value, 1);
            Assert.Equal(new[] { 56f, 55.5f, 54f }, e.Nucleos);
            Assert.Equal(6.1f, e.Uso.Value, 1);
            Assert.Equal(32f, e.Pedido.Value, 1);
            Assert.Equal(32f, e.Ventilador.Value, 1);
            Assert.Equal(1560f, e.Rpm.Value, 1);
            Assert.Equal(46f, e.Gpu.Value, 1);
            Assert.Equal(22f, e.GpuUso.Value, 1);
            Assert.Equal(23f, e.GpuVentilador.Value, 1);
            Assert.Equal(1099f, e.GpuRpm.Value, 1);
            Assert.Null(e.Luces);
            Assert.Equal(ejemplo + ";luces=", e.ATexto());
        }
    }
}
