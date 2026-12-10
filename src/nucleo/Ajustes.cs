using System;
using System.IO;
using System.Text;

namespace XeonControl.Nucleo
{
    // Saved user choices for the fan curve mode, graphics card fan option, and case lights.
    public sealed class Ajustes
    {
        public const string ModoPredeterminado = "automatico";
        public const string GraficaPredeterminada = "sola";

        public static string CarpetaPredeterminada =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "XeonControl");

        public static string RutaPredeterminada =>
            Path.Combine(CarpetaPredeterminada, "ajustes.txt");

        public string Modo { get; set; } = ModoPredeterminado;
        public string Grafica { get; set; } = GraficaPredeterminada;
        public bool Luces { get; set; } = true;
        public string Ruta { get; set; } = RutaPredeterminada;

        public static bool GraficaValida(string valor)
        {
            return valor == "sola" || valor == "60" || valor == "80" || valor == "100";
        }

        public static Ajustes Cargar(string ruta = null)
        {
            string destino = string.IsNullOrWhiteSpace(ruta) ? RutaPredeterminada : ruta;
            var ajustes = new Ajustes { Ruta = destino };

            try
            {
                if (!File.Exists(destino)) return ajustes;

                foreach (string linea in File.ReadAllLines(destino, Encoding.UTF8))
                {
                    int igual = linea.IndexOf('=');
                    if (igual <= 0) continue;

                    string clave = linea.Substring(0, igual).Trim();
                    string valor = linea.Substring(igual + 1).Trim();

                    if (clave == "modo" && Nucleo.Modo.Buscar(valor) != null)
                    {
                        ajustes.Modo = valor;
                    }
                    else if (clave == "grafica" && GraficaValida(valor))
                    {
                        ajustes.Grafica = valor;
                    }
                    else if (clave == "luces" && (valor == "0" || valor == "1"))
                    {
                        ajustes.Luces = valor == "1";
                    }
                }
            }
            catch
            {
                // Missing or unreadable settings fall back to defaults without failing.
            }

            return ajustes;
        }

        public void Guardar(string ruta = null)
        {
            string destino = string.IsNullOrWhiteSpace(ruta) ? Ruta : ruta;
            string contenido =
                "modo=" + Modo + Environment.NewLine +
                "grafica=" + Grafica + Environment.NewLine +
                "luces=" + (Luces ? "1" : "0") + Environment.NewLine;
            ArchivoAjustes.Guardar(destino, contenido);
        }

        internal string GuardarCambio(Action<string> registrar)
        {
            try
            {
                Guardar();
                return "ok";
            }
            catch (Exception ex)
            {
                registrar("Error al guardar ajustes: " + ex.Message);
                string motivo = ex.Message.Split('\r', '\n')[0];
                return "aviso aplicado pero no guardado: " + (motivo.Length <= 120 ? motivo : motivo.Substring(0, 117) + "...");
            }
        }
    }
}
