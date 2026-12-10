// Entry point for the Xeon Control tray application, icon generator, and headless PNG capture utility.
// Commands:
//   XeonControl.Ventana.exe [--inicio]
//       Runs the Xeon Control tray icon and pop-up window (hidden at startup when --inicio is passed).
//   XeonControl.Ventana.exe captura <ruta.png> <panel|ajustes> [linea de estado] [segundos de reloj]
//       Renders the requested view at 100 % scale into a 340 x 774 PNG image and exits with code 0.
//   XeonControl.Ventana.exe icono <ruta.ico> [hoja.png]
//       Generates the multi-size application icon and optional preview sheet and exits with code 0.
//   XeonControl.Ventana.exe temperatura <hoja.png>
//       Generates the temperature tray icon preview sheet and exits with code 0.

using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using XeonControl.Nucleo;

namespace XeonControl.Ventana
{
    static class Programa
    {
        const long SegundosRelojPredeterminados = 8056;
        const string NombreMutex = @"Local\XeonControl.Ventana";

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(uint dwProcessId);

        [DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        [STAThread]
        static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                if (string.Equals(args[0], "captura", StringComparison.OrdinalIgnoreCase))
                {
                    return EjecutarCaptura(args);
                }

                if (string.Equals(args[0], "icono", StringComparison.OrdinalIgnoreCase))
                {
                    return EjecutarIcono(args);
                }

                if (string.Equals(args[0], "temperatura", StringComparison.OrdinalIgnoreCase))
                {
                    return EjecutarTemperatura(args);
                }
            }

            bool iniciarOculta = args != null && args.Length > 0 &&
                string.Equals(args[0], "--inicio", StringComparison.OrdinalIgnoreCase);

            bool primera;
            using (new Mutex(true, NombreMutex, out primera))
            {
                if (primera)
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.Run(new Ventana(iniciarOculta));
                    return 0;
                }
            }

            if (!iniciarOculta)
            {
                for (int i = 0; i < 50; i++)
                {
                    if (AvisarInstanciaExistente())
                    {
                        return 0;
                    }
                    Thread.Sleep(100);
                }
            }

            return 0;
        }

        static bool AvisarInstanciaExistente()
        {
            bool encontrado = false;
            IntPtr h = IntPtr.Zero;
            while ((h = FindWindowEx(IntPtr.Zero, h, null, Ventana.TituloVentana)) != IntPtr.Zero)
            {
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (pid != 0)
                {
                    AllowSetForegroundWindow(pid);
                }
                PostMessage(h, Ventana.MensajeMostrarPanel, IntPtr.Zero, IntPtr.Zero);
                encontrado = true;
            }
            return encontrado;
        }

        static int EjecutarIcono(string[] args)
        {
            if (args.Length < 2)
            {
                Console.Error.WriteLine("Uso: icono <ruta.ico> [hoja.png]");
                return 1;
            }

            Icono.GuardarIco(args[1]);
            if (args.Length >= 3 && !string.IsNullOrWhiteSpace(args[2]))
            {
                Icono.GuardarHoja(args[2]);
            }

            return 0;
        }

        static int EjecutarTemperatura(string[] args)
        {
            if (args.Length < 2 || string.IsNullOrWhiteSpace(args[1]))
            {
                Console.Error.WriteLine("Uso: temperatura <hoja.png>");
                return 1;
            }

            IconoTemperatura.GuardarHoja(args[1]);
            return 0;
        }

        static int EjecutarCaptura(string[] args)
        {
            if (args.Length < 3)
            {
                Console.Error.WriteLine("Uso: captura <ruta.png> <panel|ajustes> [linea de estado] [segundos de reloj]");
                return 1;
            }

            string ruta = args[1];
            string tipoVista = args[2];
            string lineaEstado = args.Length >= 4 ? args[3] : null;
            long segundosReloj = SegundosRelojPredeterminados;

            if (args.Length >= 5 && !string.IsNullOrWhiteSpace(args[4]))
            {
                if (!long.TryParse(args[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out segundosReloj))
                {
                    segundosReloj = SegundosRelojPredeterminados;
                }
            }

            Estado estado = null;
            if (!string.IsNullOrWhiteSpace(lineaEstado) && lineaEstado.Trim() != "-")
            {
                estado = Estado.DeTexto(lineaEstado);
            }

            var vista = new EstadoVista
            {
                AjustesAbiertos = string.Equals(tipoVista, "ajustes", StringComparison.OrdinalIgnoreCase),
            };

            string directorio = Path.GetDirectoryName(Path.GetFullPath(ruta));
            if (!string.IsNullOrEmpty(directorio) && !Directory.Exists(directorio))
            {
                Directory.CreateDirectory(directorio);
            }

            using (var bmp = new Bitmap(Estilo.AnchoBase, Estilo.AltoBase, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                Panel.Dibujar(g, estado, segundosReloj, vista, 1f);
                bmp.Save(ruta, ImageFormat.Png);
            }

            return 0;
        }
    }
}
