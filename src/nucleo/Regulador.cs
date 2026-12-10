using System;
using System.Collections.Generic;

namespace XeonControl.Nucleo
{
    // Filters short temperature spikes and limits fan acceleration and deceleration per second.
    public sealed class Regulador
    {
        public const int VentanaLecturas = 3;
        public const int FallosTolerados = 3;
        public const float UmbralReferencia = 1f;
        public const float TemperaturaSeguridad = 76f;
        public const float SubidaMaxima = 10f;
        public const float BajadaMaxima = 1f;
        public const float TemperaturaMinimaValida = 5f;
        public const float TemperaturaMaximaValida = 110f;

        readonly List<float> lecturas = new List<float>(VentanaLecturas);
        float? referencia;
        float? ultimaSalida;
        int fallosConsecutivos;

        public bool Seguridad { get; private set; }

        public static bool TemperaturaValida(float? temperatura)
        {
            return temperatura >= TemperaturaMinimaValida && temperatura <= TemperaturaMaximaValida;
        }

        public float? Paso(Modo modo, float? temperatura)
        {
            if (modo == null) throw new ArgumentNullException(nameof(modo));

            if (!TemperaturaValida(temperatura))
            {
                fallosConsecutivos++;
                if (fallosConsecutivos >= FallosTolerados)
                {
                    lecturas.Clear();
                    referencia = null;
                    ultimaSalida = null;
                    Seguridad = false;
                    return null;
                }
                return ultimaSalida;
            }

            fallosConsecutivos = 0;
            float actual = temperatura.Value;

            if (lecturas.Count == VentanaLecturas) lecturas.RemoveAt(0);
            lecturas.Add(actual);

            float sostenida = lecturas[0];
            for (int i = 1; i < lecturas.Count; i++)
            {
                if (lecturas[i] < sostenida) sostenida = lecturas[i];
            }

            if (!referencia.HasValue || Math.Abs(sostenida - referencia.Value) >= UmbralReferencia)
            {
                referencia = sostenida;
            }

            Seguridad = actual >= TemperaturaSeguridad;
            float objetivo = Seguridad ? 100f : modo.Porcentaje(referencia.Value);

            float salida;
            if (!ultimaSalida.HasValue || Seguridad)
            {
                salida = objetivo;
            }
            else if (objetivo > ultimaSalida.Value)
            {
                salida = Math.Min(objetivo, ultimaSalida.Value + SubidaMaxima);
            }
            else if (objetivo < ultimaSalida.Value)
            {
                salida = Math.Max(objetivo, ultimaSalida.Value - BajadaMaxima);
            }
            else
            {
                salida = ultimaSalida.Value;
            }

            ultimaSalida = salida;
            return salida;
        }
    }
}
