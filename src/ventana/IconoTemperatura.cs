using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using XeonControl.Nucleo;

namespace XeonControl.Ventana
{
    // Renders the 16x16 temperature tray icons and their diagnostic preview sheet.
    public static class IconoTemperatura
    {
        const float LadoBase = 16f;
        const float AltoEtiquetaBase = 5.6f;
        const float BaseEtiquetaY = 5f;
        const float AltoValorBase = 11f;
        const float BaseValorY = 15.2f;

        static readonly Color ColorEtiqueta = Color.FromArgb(0x8A, 0x90, 0x99);
        static readonly Color ColorNominal = Color.FromArgb(0xE6, 0xE8, 0xEA);
        static readonly Color ColorPrecaucion = Color.FromArgb(0xD9, 0x9A, 0x3D);
        static readonly Color ColorLimite = Color.FromArgb(0xE8, 0x43, 0x2E);
        static readonly Color FondoHoja = Color.FromArgb(0x1B, 0x1D, 0x22);

        public static string FormatearValor(float? temperatura)
        {
            if (!temperatura.HasValue || float.IsNaN(temperatura.Value) || float.IsInfinity(temperatura.Value))
            {
                return "--";
            }

            int redondeada = (int)Math.Round((double)temperatura.Value, MidpointRounding.AwayFromZero);
            if (redondeada >= 100)
            {
                redondeada = 99;
            }
            else if (redondeada < 0)
            {
                redondeada = 0;
            }

            return redondeada.ToString(CultureInfo.InvariantCulture);
        }

        public static Color ResolverColor(float? temperatura, float limite)
        {
            if (!temperatura.HasValue || float.IsNaN(temperatura.Value) || float.IsInfinity(temperatura.Value))
            {
                return ColorEtiqueta;
            }

            EstadoTermico estado = Presentacion.EvaluarEstadoTermico(temperatura.Value, limite);
            switch (estado)
            {
                case EstadoTermico.Limite:
                    return ColorLimite;
                case EstadoTermico.Precaucion:
                    return ColorPrecaucion;
                default:
                    return ColorNominal;
            }
        }

        public static Bitmap Dibujar(int lado, string etiqueta, float? temperatura, float limite)
        {
            if (lado < 1) lado = 16;
            float escala = lado / LadoBase;

            string textoEtiqueta = string.IsNullOrEmpty(etiqueta) ? "" : etiqueta;
            string textoValor = FormatearValor(temperatura);
            Color colorValor = ResolverColor(temperatura, limite);

            var bmp = new Bitmap(lado, lado, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            using (Font fuenteEtiqueta = CrearFuente(AltoEtiquetaBase * escala))
            using (Font fuenteValor = CrearFuente(AltoValorBase * escala))
            using (var brochaEtiqueta = new SolidBrush(ColorEtiqueta))
            using (var brochaValor = new SolidBrush(colorValor))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                DibujarCentradoEnBase(g, textoEtiqueta, fuenteEtiqueta, brochaEtiqueta, 8f * escala, BaseEtiquetaY * escala);
                DibujarCentradoEnBase(g, textoValor, fuenteValor, brochaValor, 8f * escala, BaseValorY * escala);
            }

            return bmp;
        }

        public static void GuardarHoja(string rutaPng)
        {
            AsegurarCarpeta(rutaPng);

            const int tamanoReal = 16;
            const int factorAmpliacion = 8;
            const int tamanoAmpliado = tamanoReal * factorAmpliacion;
            const int margen = 24;
            const int separacionColumnas = 24;
            const int separacionFilas = 20;
            const int cantidad = 4;

            int ancho = (margen * 2) + (cantidad * tamanoAmpliado) + ((cantidad - 1) * separacionColumnas);
            int alto = margen + tamanoReal + separacionFilas + tamanoAmpliado + margen;

            string[] etiquetas = { "CPU", "CPU", "GPU", "CPU" };
            float?[] temperaturas = { 54f, 68f, 81f, null };
            float[] limites =
            {
                Presentacion.LimiteCpu,
                Presentacion.LimiteCpu,
                Presentacion.LimiteGrafica,
                Presentacion.LimiteCpu,
            };

            using (var hoja = new Bitmap(ancho, alto, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(hoja))
            {
                g.Clear(FondoHoja);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;

                int yReal = margen;
                int yAmpliado = margen + tamanoReal + separacionFilas;

                for (int i = 0; i < cantidad; i++)
                {
                    int xColumna = margen + i * (tamanoAmpliado + separacionColumnas);
                    int xReal = xColumna + (tamanoAmpliado - tamanoReal) / 2;

                    using (Bitmap icono = Dibujar(tamanoReal, etiquetas[i], temperaturas[i], limites[i]))
                    {
                        g.DrawImage(icono, new Rectangle(xReal, yReal, tamanoReal, tamanoReal));
                        g.DrawImage(icono, new Rectangle(xColumna, yAmpliado, tamanoAmpliado, tamanoAmpliado));
                    }
                }

                hoja.Save(rutaPng, ImageFormat.Png);
            }
        }

        static void DibujarCentradoEnBase(Graphics g, string texto, Font fuente, Brush brocha, float xCentro, float yBase)
        {
            if (string.IsNullOrEmpty(texto)) return;

            FontFamily familia = fuente.FontFamily;
            FontStyle estilo = fuente.Style;
            float ascenso = fuente.Size * familia.GetCellAscent(estilo) / (float)familia.GetEmHeight(estilo);
            float yArriba = yBase - ascenso;

            using (var formato = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                formato.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                SizeF tam = g.MeasureString(texto, fuente, PointF.Empty, formato);
                float xIzquierda = xCentro - (tam.Width / 2f);
                g.DrawString(texto, fuente, brocha, new PointF(xIzquierda, yArriba), formato);
            }
        }

        static Font CrearFuente(float tamanoPx)
        {
            var fuente = new Font("Bahnschrift", tamanoPx, FontStyle.Bold, GraphicsUnit.Pixel);
            if (string.Equals(fuente.Name, "Bahnschrift", StringComparison.OrdinalIgnoreCase))
            {
                return fuente;
            }
            fuente.Dispose();
            return new Font("Segoe UI", tamanoPx, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        static void AsegurarCarpeta(string rutaArchivo)
        {
            string carpeta = Path.GetDirectoryName(Path.GetFullPath(rutaArchivo));
            if (!string.IsNullOrEmpty(carpeta) && !Directory.Exists(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }
        }
    }
}
