using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class GestorLucesPruebas
    {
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

        static Ajustes CrearAjustesTemporales(out string carpeta, out string ruta)
        {
            carpeta = Path.Combine(Path.GetTempPath(), "XeonControlLuces_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(carpeta);
            ruta = Path.Combine(carpeta, "ajustes.txt");
            return Ajustes.Cargar(ruta);
        }

        [Fact]
        public void PedirConExitoGuardaAjusteYActualizaEncendidas()
        {
            Ajustes ajustes = CrearAjustesTemporales(out string carpeta, out string ruta);
            try
            {
                var luces = new LucesFalsas { Resultado = true };
                var registros = new List<string>();
                var gestor = new GestorLuces(luces, ajustes, registros.Add);

                Assert.Null(gestor.Encendidas);

                Assert.Equal("ok", gestor.Pedir(false));
                Assert.Single(luces.Llamadas);
                Assert.False(luces.Llamadas[0]);
                Assert.False(ajustes.Luces);
                Assert.Equal(false, gestor.Encendidas);
                Assert.Contains("luces=0", File.ReadAllText(ruta));
                Assert.Single(registros);
            }
            finally
            {
                Directory.Delete(carpeta, true);
            }
        }

        [Fact]
        public void PedirConFalloDevuelveErrorNoGuardaYDejaEncendidasNulo()
        {
            Ajustes ajustes = CrearAjustesTemporales(out string carpeta, out string ruta);
            try
            {
                var luces = new LucesFalsas { Resultado = true };
                var gestor = new GestorLuces(luces, ajustes, _ => { });

                Assert.Equal("ok", gestor.Pedir(true));
                Assert.Equal(true, gestor.Encendidas);

                luces.Resultado = false;
                Assert.Equal("error no se encuentra el controlador de luces", gestor.Pedir(false));
                Assert.True(ajustes.Luces);
                Assert.True(Ajustes.Cargar(ruta).Luces);
                Assert.Null(gestor.Encendidas);
            }
            finally
            {
                Directory.Delete(carpeta, true);
            }
        }

        [Fact]
        public void MantenerAplicaAlInicioReintentaSoloTrasTreintaSegundosYReaplicaAlDespertar()
        {
            Ajustes ajustes = CrearAjustesTemporales(out string carpeta, out _);
            try
            {
                ajustes.Luces = false;
                var luces = new LucesFalsas { Resultado = false };
                var registros = new List<string>();
                var gestor = new GestorLuces(luces, ajustes, registros.Add);
                var t0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

                // First call at start attempts and logs the missing controller once.
                gestor.Mantener(t0);
                Assert.Single(luces.Llamadas);
                Assert.False(luces.Llamadas[0]);
                Assert.Null(gestor.Encendidas);
                Assert.Single(registros);

                // Calls before 30 seconds do not retry and do not log again.
                gestor.Mantener(t0.AddSeconds(5));
                gestor.Mantener(t0.AddSeconds(29));
                Assert.Single(luces.Llamadas);
                Assert.Single(registros);

                // At 30 seconds it retries; still missing -> still only one missing log line.
                gestor.Mantener(t0.AddSeconds(30));
                Assert.Equal(2, luces.Llamadas.Count);
                Assert.Single(registros);

                // Next retry after another 30 seconds succeeds -> logs applied and stops retrying.
                luces.Resultado = true;
                gestor.Mantener(t0.AddSeconds(60));
                Assert.Equal(3, luces.Llamadas.Count);
                Assert.Equal(false, gestor.Encendidas);
                Assert.Equal(2, registros.Count);

                gestor.Mantener(t0.AddSeconds(120));
                Assert.Equal(3, luces.Llamadas.Count);

                // Reaplicar marks it pending again so the next Mantener applies immediately.
                gestor.Reaplicar();
                gestor.Mantener(t0.AddSeconds(125));
                Assert.Equal(4, luces.Llamadas.Count);
                Assert.Equal(false, gestor.Encendidas);
            }
            finally
            {
                Directory.Delete(carpeta, true);
            }
        }
    }
}
