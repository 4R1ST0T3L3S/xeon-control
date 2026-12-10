using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace XeonControl.Nucleo
{
    // Serializable engine status snapshot sent over the named pipe.
    public sealed class Estado
    {
        public string Modo { get; set; } = Ajustes.ModoPredeterminado;
        public string Grafica { get; set; } = Ajustes.GraficaPredeterminada;
        public bool Control { get; set; }
        public bool Seguridad { get; set; }
        public float? Cpu { get; set; }
        public float[] Nucleos { get; set; } = new float[0];
        public float? Uso { get; set; }
        public float? Pedido { get; set; }
        public float? Ventilador { get; set; }
        public float? Rpm { get; set; }
        public float? Gpu { get; set; }
        public float? GpuUso { get; set; }
        public float? GpuVentilador { get; set; }
        public float? GpuRpm { get; set; }
        public bool? Luces { get; set; }

        internal Estado Copiar()
        {
            var copia = (Estado)MemberwiseClone();
            copia.Nucleos = (float[])Nucleos?.Clone();
            return copia;
        }

        public string ATexto()
        {
            var sb = new StringBuilder(160);
            sb.Append("modo=").Append(Modo ?? "");
            sb.Append(";grafica=").Append(Grafica ?? "");
            sb.Append(";control=").Append(Control ? "1" : "0");
            sb.Append(";seguridad=").Append(Seguridad ? "1" : "0");
            sb.Append(";cpu=").Append(Formatear(Cpu));
            sb.Append(";nucleos=").Append(FormatearLista(Nucleos));
            sb.Append(";uso=").Append(Formatear(Uso));
            sb.Append(";pedido=").Append(Formatear(Pedido));
            sb.Append(";ventilador=").Append(Formatear(Ventilador));
            sb.Append(";rpm=").Append(Formatear(Rpm));
            sb.Append(";gpu=").Append(Formatear(Gpu));
            sb.Append(";gpuUso=").Append(Formatear(GpuUso));
            sb.Append(";gpuVentilador=").Append(Formatear(GpuVentilador));
            sb.Append(";gpuRpm=").Append(Formatear(GpuRpm));
            sb.Append(";luces=").Append(Luces.HasValue ? (Luces.Value ? "1" : "0") : "");
            return sb.ToString();
        }

        public static Estado DeTexto(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            var estado = new Estado { Modo = null, Grafica = null };
            bool hayControl = false, haySeguridad = false;

            string[] partes = texto.Trim().Split(';');
            foreach (string parte in partes)
            {
                int igual = parte.IndexOf('=');
                if (igual <= 0) continue;

                string clave = parte.Substring(0, igual).Trim();
                string valor = parte.Substring(igual + 1).Trim();

                switch (clave)
                {
                    case "modo":
                        if (Nucleo.Modo.Buscar(valor) == null) return null;
                        estado.Modo = valor;
                        break;
                    case "grafica":
                        if (!Ajustes.GraficaValida(valor)) return null;
                        estado.Grafica = valor;
                        break;
                    case "control":
                        if (valor != "0" && valor != "1") return null;
                        hayControl = true;
                        estado.Control = valor == "1";
                        break;
                    case "seguridad":
                        if (valor != "0" && valor != "1") return null;
                        haySeguridad = true;
                        estado.Seguridad = valor == "1";
                        break;
                    case "cpu":
                        estado.Cpu = Parsear(valor);
                        break;
                    case "nucleos":
                        estado.Nucleos = ParsearLista(valor);
                        break;
                    case "uso":
                        estado.Uso = Parsear(valor);
                        break;
                    case "pedido":
                        estado.Pedido = Parsear(valor);
                        break;
                    case "ventilador":
                        estado.Ventilador = Parsear(valor);
                        break;
                    case "rpm":
                        estado.Rpm = Parsear(valor);
                        break;
                    case "gpu":
                        estado.Gpu = Parsear(valor);
                        break;
                    case "gpuUso":
                        estado.GpuUso = Parsear(valor);
                        break;
                    case "gpuVentilador":
                        estado.GpuVentilador = Parsear(valor);
                        break;
                    case "gpuRpm":
                        estado.GpuRpm = Parsear(valor);
                        break;
                    case "luces":
                        estado.Luces = valor == "1" ? true : valor == "0" ? false : (bool?)null;
                        break;
                }
            }

            return estado.Modo != null && estado.Grafica != null && hayControl && haySeguridad ? estado : null;
        }

        static string Formatear(float? valor)
        {
            return valor.HasValue ? valor.Value.ToString("0.#", CultureInfo.InvariantCulture) : "";
        }

        static string FormatearLista(float[] valores)
        {
            if (valores == null || valores.Length == 0) return "";
            var sb = new StringBuilder(valores.Length * 5);
            for (int i = 0; i < valores.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(valores[i].ToString("0.#", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        static float? Parsear(string valor)
        {
            if (string.IsNullOrEmpty(valor)) return null;
            return float.TryParse(valor, NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? n : (float?)null;
        }

        static float[] ParsearLista(string valor)
        {
            if (string.IsNullOrEmpty(valor)) return new float[0];
            string[] items = valor.Split(',');
            var resultado = new List<float>(items.Length);
            foreach (string item in items)
            {
                if (float.TryParse(item.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float n))
                {
                    resultado.Add(n);
                }
            }
            return resultado.ToArray();
        }
    }
}
