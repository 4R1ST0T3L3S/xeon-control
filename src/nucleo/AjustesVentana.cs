using System;
using System.IO;
using System.Text;

namespace XeonControl.Nucleo
{
    // Saved per-user window preferences for tray readings and last manual mode.
    public sealed class AjustesVentana
    {
        public const string UltimoManualPredeterminado = "normal";

        public static string CarpetaPredeterminada =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XeonControl");

        public static string RutaPredeterminada =>
            Path.Combine(CarpetaPredeterminada, "ventana.txt");

        public bool TrayCpu { get; set; }
        public bool TrayGpu { get; set; }
        public string UltimoManual { get; set; } = UltimoManualPredeterminado;
        public string Ruta { get; set; } = RutaPredeterminada;

        public static bool ModoManualValido(string valor)
        {
            return !string.IsNullOrEmpty(valor) && valor != Modo.Automatico.Clave && Modo.Buscar(valor) != null;
        }

        public static AjustesVentana Cargar(string ruta = null)
        {
            string destino = string.IsNullOrWhiteSpace(ruta) ? RutaPredeterminada : ruta;
            var ajustes = new AjustesVentana { Ruta = destino };

            try
            {
                if (!File.Exists(destino)) return ajustes;

                foreach (string linea in File.ReadAllLines(destino, Encoding.UTF8))
                {
                    int igual = linea.IndexOf('=');
                    if (igual <= 0) continue;

                    string clave = linea.Substring(0, igual).Trim();
                    string valor = linea.Substring(igual + 1).Trim();

                    if (clave == "trayCpu" && (valor == "0" || valor == "1"))
                    {
                        ajustes.TrayCpu = valor == "1";
                    }
                    else if (clave == "trayGpu" && (valor == "0" || valor == "1"))
                    {
                        ajustes.TrayGpu = valor == "1";
                    }
                    else if (clave == "ultimoManual" && ModoManualValido(valor))
                    {
                        ajustes.UltimoManual = valor;
                    }
                }
            }
            catch
            {
                // Missing or unreadable preferences fall back to defaults without failing.
            }

            return ajustes;
        }

        public void Guardar(string ruta = null)
        {
            string destino = string.IsNullOrWhiteSpace(ruta) ? Ruta : ruta;
            string modoManual = ModoManualValido(UltimoManual) ? UltimoManual : UltimoManualPredeterminado;
            string contenido =
                "trayCpu=" + (TrayCpu ? "1" : "0") + Environment.NewLine +
                "trayGpu=" + (TrayGpu ? "1" : "0") + Environment.NewLine +
                "ultimoManual=" + modoManual + Environment.NewLine;
            ArchivoAjustes.Guardar(destino, contenido);
        }
    }
}
