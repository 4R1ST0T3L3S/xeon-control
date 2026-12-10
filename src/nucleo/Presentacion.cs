using System;
using System.Globalization;

namespace XeonControl.Nucleo
{
    public enum EstadoTermico
    {
        Nominal,
        Precaucion,
        Limite,
    }

    // Pure presentation rules that format readings and modes for the panel.
    public static class Presentacion
    {
        public const float LimiteCpu = 80f;
        public const float LimiteGrafica = 84f;

        public static int Redondear(float valor)
        {
            return (int)Math.Round((double)valor, MidpointRounding.AwayFromZero);
        }

        public static EstadoTermico EvaluarEstadoTermico(float temperatura, float limite)
        {
            if (temperatura >= limite - 5f) return EstadoTermico.Limite;
            if (temperatura >= limite - 15f) return EstadoTermico.Precaucion;
            return EstadoTermico.Nominal;
        }

        public static string TextoEstadoTermico(EstadoTermico estado)
        {
            switch (estado)
            {
                case EstadoTermico.Limite:
                    return "Límite";
                case EstadoTermico.Precaucion:
                    return "Precaución";
                default:
                    return "Nominal";
            }
        }

        public static string TextoEstadoTermico(float temperatura, float limite)
        {
            return TextoEstadoTermico(EvaluarEstadoTermico(temperatura, limite));
        }

        public static string TextoMargen(float temperatura, float limite)
        {
            int margen = Math.Max(0, Redondear(limite - temperatura));
            return margen.ToString(CultureInfo.InvariantCulture) + "°";
        }

        public static string TextoMargen(float? temperatura, float limite)
        {
            return temperatura.HasValue ? TextoMargen(temperatura.Value, limite) : "--";
        }

        public static string TextoCurva(Modo modo)
        {
            if (modo == null) modo = Modo.Automatico;
            int min = Redondear(modo.Minimo);
            int max = Redondear(modo.Maximo);
            if (min == max)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0} % fijo", max);
            }

            int hasta = Redondear(modo.HastaTemperatura);
            int en = Redondear(modo.EnTemperatura);
            return string.Format(CultureInfo.InvariantCulture, "{0} % hasta {1}° \u00B7 {2} % a {3}°", min, hasta, max, en);
        }

        public static int IndiceNucleoMasCaliente(float[] nucleos)
        {
            if (nucleos == null || nucleos.Length == 0) return -1;
            int indiceMax = 0;
            float valorMax = nucleos[0];
            for (int i = 1; i < nucleos.Length; i++)
            {
                if (nucleos[i] > valorMax)
                {
                    valorMax = nucleos[i];
                    indiceMax = i;
                }
            }
            return indiceMax;
        }

        public static string TextoNucleoMasCaliente(float[] nucleos)
        {
            int indice = IndiceNucleoMasCaliente(nucleos);
            if (indice < 0) return "--";
            return string.Format(CultureInfo.InvariantCulture, "máx N{0:00} {1}°", indice + 1, Redondear(nucleos[indice]));
        }

        public static float FraccionBarraNucleo(float temperatura)
        {
            float fraccion = (temperatura - 30f) / 50f;
            if (fraccion < 0.04f) return 0.04f;
            if (fraccion > 1f) return 1f;
            return fraccion;
        }

        public static string TextoRpm(float rpm)
        {
            int redondeado = (int)Math.Round(rpm / 10.0, MidpointRounding.AwayFromZero) * 10;
            return redondeado.ToString(CultureInfo.InvariantCulture) + " rpm";
        }

        public static string TextoRpm(float? rpm)
        {
            return rpm.HasValue ? TextoRpm(rpm.Value) : "--";
        }

        public static string TextoReloj(long segundos)
        {
            if (segundos < 0) segundos = 0;
            long horas = segundos / 3600;
            long minutos = (segundos % 3600) / 60;
            long resto = segundos % 60;
            return string.Format(CultureInfo.InvariantCulture, "T+ {0:00}:{1:00}:{2:00}", horas, minutos, resto);
        }

        public static string TextoEstadoGrafica(string grafica)
        {
            if (string.IsNullOrEmpty(grafica) || grafica == "sola") return "se regula sola";
            return string.Format(CultureInfo.InvariantCulture, "fija al {0} %", grafica);
        }

        public static string TituloManual(Modo modo)
        {
            if (modo == null || modo.Clave == Modo.Automatico.Clave) return "Manual";
            return modo.Nombre;
        }

        public static string DescripcionManual(Modo modo)
        {
            if (modo == null || modo.Clave == Modo.Automatico.Clave) return "Elige un modo para mandar tú.";
            return modo.Descripcion;
        }

        public static string TextoEntero(float? valor)
        {
            return valor.HasValue ? Redondear(valor.Value).ToString(CultureInfo.InvariantCulture) : "--";
        }

        public static string TextoGrados(float? valor)
        {
            return valor.HasValue ? Redondear(valor.Value).ToString(CultureInfo.InvariantCulture) + "°" : "--";
        }

        public static string TextoPorcentaje(float? valor)
        {
            return valor.HasValue ? Redondear(valor.Value).ToString(CultureInfo.InvariantCulture) + " %" : "--";
        }
    }
}
