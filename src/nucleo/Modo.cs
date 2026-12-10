using System.Collections.Generic;

namespace XeonControl.Nucleo
{
    // Fan speed curve defined by a flat minimum, a linear ramp, and a flat maximum.
    public sealed class Modo
    {
        public string Clave { get; }
        public string Nombre { get; }
        public string Descripcion { get; }
        public float Minimo { get; }
        public float HastaTemperatura { get; }
        public float Maximo { get; }
        public float EnTemperatura { get; }

        public Modo(string clave, float minimo, float hastaTemperatura, float maximo, float enTemperatura, string nombre = "", string descripcion = "")
        {
            Clave = clave;
            Nombre = nombre ?? "";
            Descripcion = descripcion ?? "";
            Minimo = minimo;
            HastaTemperatura = hastaTemperatura;
            Maximo = maximo;
            EnTemperatura = enTemperatura;
        }

        public static readonly Modo Automatico = new Modo("automatico", 15f, 52f, 100f, 72f, "Automático", "Se regula solo según la temperatura.");
        public static readonly Modo Noche = new Modo("noche", 10f, 62f, 70f, 74f, "Noche", "Mínimo ruido.");
        public static readonly Modo Silencioso = new Modo("silencioso", 15f, 55f, 80f, 72f, "Silencioso", "Bajo, para trabajar o ver series.");
        public static readonly Modo Normal = new Modo("normal", 45f, 62f, 100f, 72f, "Normal", "Tu 45 % de siempre.");
        public static readonly Modo Rendimiento = new Modo("rendimiento", 60f, 55f, 100f, 68f, "Rendimiento", "Renders y trabajo pesado.");
        public static readonly Modo Turbo = new Modo("turbo", 100f, 0f, 100f, 100f, "Turbo", "Todo al 100 %, ruidoso.");

        public static readonly IReadOnlyList<Modo> Todos = new[]
        {
            Automatico,
            Noche,
            Silencioso,
            Normal,
            Rendimiento,
            Turbo,
        };

        public float Porcentaje(float temperatura)
        {
            if (temperatura <= HastaTemperatura) return Minimo;
            if (temperatura >= EnTemperatura) return Maximo;
            return Minimo + (temperatura - HastaTemperatura) * (Maximo - Minimo) / (EnTemperatura - HastaTemperatura);
        }

        public static Modo Buscar(string clave)
        {
            if (clave == null) return null;
            for (int i = 0; i < Todos.Count; i++)
            {
                if (Todos[i].Clave == clave) return Todos[i];
            }
            return null;
        }
    }
}
