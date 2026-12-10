using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace XeonControl.Ventana
{
    // Renders the "Arco largo" application and tray icon with true alpha transparency.
    public static class Icono
    {
        static readonly Color ColorBlanco = Color.FromArgb(0xE6, 0xE8, 0xEA);
        static readonly Color ColorRojo = Color.FromArgb(0xE8, 0x43, 0x2E);
        static readonly Color FondoHoja = Color.FromArgb(0x80, 0x80, 0x80);
        static readonly int[] TamanosIco = { 16, 20, 24, 32, 40, 48, 64, 256 };

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool DestroyIcon(IntPtr hIcon);

        public static Bitmap Dibujar(int tamano)
        {
            if (tamano <= 0) tamano = 16;
            float escala = tamano / 32f;

            var bmp = new Bitmap(tamano, tamano, PixelFormat.Format32bppArgb);
            PointF[] trazoBlanco =
            {
                new PointF(9f * escala, 8f * escala),
                new PointF(13.8f * escala, 8f * escala),
                new PointF(23f * escala, 24f * escala),
                new PointF(18.2f * escala, 24f * escala),
            };

            using (GraphicsPath trazoRojo = CrearTrazoRojo(escala))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                using (var brochaBlanca = new SolidBrush(ColorBlanco))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.Clear(Color.Transparent);
                    g.FillPolygon(brochaBlanca, trazoBlanco);
                }

                // Cut out a 1.2-unit transparent band around the red trail from the white stroke.
                using (var mascara = new Bitmap(tamano, tamano, PixelFormat.Format32bppArgb))
                {
                    using (Graphics gm = Graphics.FromImage(mascara))
                    using (var lapizBanda = new Pen(Color.Black, 2.4f * escala)
                    {
                        LineJoin = LineJoin.Round,
                        StartCap = LineCap.Round,
                        EndCap = LineCap.Round,
                    })
                    {
                        gm.SmoothingMode = SmoothingMode.AntiAlias;
                        gm.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        gm.Clear(Color.Transparent);
                        gm.FillPath(Brushes.Black, trazoRojo);
                        gm.DrawPath(lapizBanda, trazoRojo);
                    }

                    RestarMascara(bmp, mascara);
                }

                using (Graphics g = Graphics.FromImage(bmp))
                using (var brochaRoja = new SolidBrush(ColorRojo))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.FillPath(brochaRoja, trazoRojo);
                }
            }

            return bmp;
        }

        public static Icon CrearIcono(int tamano)
        {
            using (Bitmap bmp = Dibujar(tamano))
            {
                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon temporal = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temporal.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        public static void GuardarIco(string rutaIco)
        {
            AsegurarCarpeta(rutaIco);

            byte[][] bloquesPng = new byte[TamanosIco.Length][];
            for (int i = 0; i < TamanosIco.Length; i++)
            {
                using (Bitmap bmp = Dibujar(TamanosIco[i]))
                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    bloquesPng[i] = ms.ToArray();
                }
            }

            using (var fs = new FileStream(rutaIco, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(fs))
            {
                // ICONDIR header: reserved (0), type (1 = icon), image count.
                bw.Write((ushort)0);
                bw.Write((ushort)1);
                bw.Write((ushort)TamanosIco.Length);

                int desplazamiento = 6 + (16 * TamanosIco.Length);
                for (int i = 0; i < TamanosIco.Length; i++)
                {
                    int t = TamanosIco[i];
                    byte dimension = t >= 256 ? (byte)0 : (byte)t;
                    byte[] datos = bloquesPng[i];

                    bw.Write(dimension);
                    bw.Write(dimension);
                    bw.Write((byte)0);
                    bw.Write((byte)0);
                    bw.Write((ushort)1);
                    bw.Write((ushort)32);
                    bw.Write((uint)datos.Length);
                    bw.Write((uint)desplazamiento);

                    desplazamiento += datos.Length;
                }

                for (int i = 0; i < bloquesPng.Length; i++)
                {
                    bw.Write(bloquesPng[i]);
                }
            }
        }

        public static void GuardarHoja(string rutaPng)
        {
            AsegurarCarpeta(rutaPng);

            const int margen = 24;
            const int tamano256 = 256;
            const int tamano16Ampliado = 16 * 8;
            const int tamano32Ampliado = 32 * 8;

            int ancho = margen + tamano256 + margen + tamano16Ampliado + margen + tamano32Ampliado + margen;
            int alto = margen + tamano256 + margen;

            using (Bitmap b256 = Dibujar(256))
            using (Bitmap b16 = Dibujar(16))
            using (Bitmap b32 = Dibujar(32))
            using (var hoja = new Bitmap(ancho, alto, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(hoja))
            {
                g.Clear(FondoHoja);

                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(b256, new Rectangle(margen, margen, tamano256, tamano256));

                // Draw the 16 px and 32 px icons enlarged 8x without smoothing to inspect pixel grid clarity.
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;

                int x16 = margen + tamano256 + margen;
                int y16 = margen + (tamano256 - tamano16Ampliado) / 2;
                g.DrawImage(b16, new Rectangle(x16, y16, tamano16Ampliado, tamano16Ampliado));

                int x32 = x16 + tamano16Ampliado + margen;
                g.DrawImage(b32, new Rectangle(x32, margen, tamano32Ampliado, tamano32Ampliado));

                hoja.Save(rutaPng, ImageFormat.Png);
            }
        }

        static GraphicsPath CrearTrazoRojo(float escala)
        {
            var ruta = new GraphicsPath();
            ruta.AddBezier(
                1.5f * escala, 28.5f * escala,
                9f * escala, 18f * escala,
                18.5f * escala, 9f * escala,
                30.5f * escala, 3f * escala);
            ruta.AddBezier(
                30.5f * escala, 3f * escala,
                21f * escala, 10f * escala,
                14f * escala, 18.5f * escala,
                7f * escala, 28.5f * escala);
            ruta.CloseFigure();
            return ruta;
        }

        static void RestarMascara(Bitmap destino, Bitmap mascara)
        {
            var rect = new Rectangle(0, 0, destino.Width, destino.Height);
            BitmapData datosDestino = destino.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            BitmapData datosMascara = mascara.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);

            try
            {
                int bytes = Math.Abs(datosDestino.Stride) * destino.Height;
                byte[] bufDestino = new byte[bytes];
                byte[] bufMascara = new byte[bytes];

                Marshal.Copy(datosDestino.Scan0, bufDestino, 0, bytes);
                Marshal.Copy(datosMascara.Scan0, bufMascara, 0, bytes);

                for (int i = 0; i < bytes; i += 4)
                {
                    int alphaMascara = bufMascara[i + 3];
                    if (alphaMascara == 0) continue;

                    int alphaDestino = bufDestino[i + 3];
                    if (alphaDestino == 0) continue;

                    int nuevoAlpha = (alphaDestino * (255 - alphaMascara) + 127) / 255;
                    if (nuevoAlpha <= 0)
                    {
                        bufDestino[i] = 0;
                        bufDestino[i + 1] = 0;
                        bufDestino[i + 2] = 0;
                        bufDestino[i + 3] = 0;
                    }
                    else
                    {
                        bufDestino[i + 3] = (byte)nuevoAlpha;
                    }
                }

                Marshal.Copy(bufDestino, 0, datosDestino.Scan0, bytes);
            }
            finally
            {
                mascara.UnlockBits(datosMascara);
                destino.UnlockBits(datosDestino);
            }
        }

        static void AsegurarCarpeta(string rutaArchivo)
        {
            string directorio = Path.GetDirectoryName(Path.GetFullPath(rutaArchivo));
            if (!string.IsNullOrEmpty(directorio) && !Directory.Exists(directorio))
            {
                Directory.CreateDirectory(directorio);
            }
        }
    }
}
