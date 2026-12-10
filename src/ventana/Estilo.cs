using System;
using System.Drawing;
using XeonControl.Nucleo;

namespace XeonControl.Ventana
{
    public enum AlineacionTexto
    {
        Izquierda,
        Centro,
        Derecha,
    }

    // Visual constants, font resolution, colour mixing, and spaced-text rendering for the NASA panel.
    public static class Estilo
    {
        public const int AnchoBase = 340;
        public const int AltoBase = 774;

        public static readonly Color Fondo = Color.FromArgb(25, 27, 31);              // #191b1f
        public static readonly Color Texto = Color.FromArgb(230, 232, 234);           // #e6e8ea
        public static readonly Color Blanco = Color.FromArgb(255, 255, 255);          // #ffffff
        public static readonly Color Gris = Color.FromArgb(138, 144, 153);            // #8a9099
        public static readonly Color GrisNota = Color.FromArgb(92, 100, 109);         // #5c646d
        public static readonly Color GrisNotaCentro = Color.FromArgb(139, 148, 158);  // #8b949e
        public static readonly Color GrisMuesca = Color.FromArgb(107, 114, 128);      // #6b7280
        public static readonly Color Pista = Color.FromArgb(36, 40, 45);              // #24282d
        public static readonly Color Calma = Color.FromArgb(111, 124, 138);           // #6f7c8a
        public static readonly Color Verde = Color.FromArgb(111, 191, 143);           // #6fbf8f
        public static readonly Color Ambar = Color.FromArgb(217, 154, 61);            // #d99a3d
        public static readonly Color Rojo = Color.FromArgb(232, 67, 46);              // #e8432e
        public static readonly Color Regla = Color.FromArgb(44, 48, 54);              // #2c3036
        public static readonly Color LineaMuesca = Color.FromArgb(58, 63, 70);        // #3a3f46
        public static readonly Color TickCurva = Color.FromArgb(74, 81, 90);          // #4a515a
        public static readonly Color FondoControl = Color.FromArgb(47, 52, 59);       // #2f343b
        public static readonly Color GuiaNucleos = Color.FromArgb(41, 230, 232, 234); // rgba(230,232,234,0.16)
        public static readonly Color GuiaCurva = Color.FromArgb(77, 230, 232, 234);   // rgba(230,232,234,0.30)

        static readonly StringFormat FormatoTipografico = CrearFormatoTipografico();

        static StringFormat CrearFormatoTipografico()
        {
            var formato = (StringFormat)StringFormat.GenericTypographic.Clone();
            formato.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
            return formato;
        }

        public static Color Mezclar(Color a, Color b, float proporcionA)
        {
            float proporcionB = 1f - proporcionA;
            int r = (int)Math.Round(a.R * proporcionA + b.R * proporcionB, MidpointRounding.AwayFromZero);
            int g = (int)Math.Round(a.G * proporcionA + b.G * proporcionB, MidpointRounding.AwayFromZero);
            int bl = (int)Math.Round(a.B * proporcionA + b.B * proporcionB, MidpointRounding.AwayFromZero);
            return Color.FromArgb(ClampCanal(r), ClampCanal(g), ClampCanal(bl));
        }

        static int ClampCanal(int valor)
        {
            if (valor < 0) return 0;
            if (valor > 255) return 255;
            return valor;
        }

        public static Color ColorEstadoPunto(EstadoTermico estado)
        {
            switch (estado)
            {
                case EstadoTermico.Limite:
                    return Rojo;
                case EstadoTermico.Precaucion:
                    return Ambar;
                default:
                    return Verde;
            }
        }

        public static Color ColorTemperaturaGrande(EstadoTermico estado)
        {
            switch (estado)
            {
                case EstadoTermico.Limite:
                    return Rojo;
                case EstadoTermico.Precaucion:
                    return Ambar;
                default:
                    return Texto;
            }
        }

        public static Color ColorTonoNucleo(EstadoTermico estado)
        {
            switch (estado)
            {
                case EstadoTermico.Limite:
                    return Rojo;
                case EstadoTermico.Precaucion:
                    return Ambar;
                default:
                    return Calma;
            }
        }

        public static Font CrearFuente(float tamanoPx, FontStyle estilo, params string[] candidatos)
        {
            if (candidatos != null)
            {
                for (int i = 0; i < candidatos.Length; i++)
                {
                    string nombre = candidatos[i];
                    var fuente = new Font(nombre, tamanoPx, estilo, GraphicsUnit.Pixel);
                    if (string.Equals(fuente.Name, nombre, StringComparison.OrdinalIgnoreCase))
                    {
                        return fuente;
                    }
                    fuente.Dispose();
                }
            }
            return new Font("Bahnschrift", tamanoPx, estilo, GraphicsUnit.Pixel);
        }

        public static SizeF MedirTexto(Graphics g, string texto, Font fuente, float espaciadoEm)
        {
            if (string.IsNullOrEmpty(texto)) return SizeF.Empty;
            if (Math.Abs(espaciadoEm) < 0.0001f)
            {
                return g.MeasureString(texto, fuente, PointF.Empty, FormatoTipografico);
            }

            float espaciadoPx = fuente.Size * espaciadoEm;
            float anchoEspacio = MedirEspacio(g, fuente);
            float anchoTotal = 0f;
            float altoMax = fuente.GetHeight(g);

            for (int i = 0; i < texto.Length; i++)
            {
                char c = texto[i];
                if (c == ' ')
                {
                    anchoTotal += anchoEspacio;
                }
                else
                {
                    SizeF tam = g.MeasureString(c.ToString(), fuente, PointF.Empty, FormatoTipografico);
                    anchoTotal += tam.Width;
                    if (tam.Height > altoMax) altoMax = tam.Height;
                }

                if (i < texto.Length - 1)
                {
                    anchoTotal += espaciadoPx;
                }
            }

            return new SizeF(anchoTotal, altoMax);
        }

        public static float DibujarTexto(Graphics g, string texto, Font fuente, Brush brocha, float x, float y, float espaciadoEm = 0f, AlineacionTexto alineacion = AlineacionTexto.Izquierda)
        {
            if (string.IsNullOrEmpty(texto)) return 0f;

            SizeF tamTotal = MedirTexto(g, texto, fuente, espaciadoEm);
            float inicioX = x;
            if (alineacion == AlineacionTexto.Centro)
            {
                inicioX = x - tamTotal.Width / 2f;
            }
            else if (alineacion == AlineacionTexto.Derecha)
            {
                inicioX = x - tamTotal.Width;
            }

            if (Math.Abs(espaciadoEm) < 0.0001f)
            {
                g.DrawString(texto, fuente, brocha, new PointF(inicioX, y), FormatoTipografico);
                return tamTotal.Width;
            }

            float espaciadoPx = fuente.Size * espaciadoEm;
            float anchoEspacio = MedirEspacio(g, fuente);
            float cursorX = inicioX;

            for (int i = 0; i < texto.Length; i++)
            {
                char c = texto[i];
                if (c == ' ')
                {
                    cursorX += anchoEspacio + espaciadoPx;
                }
                else
                {
                    string s = c.ToString();
                    g.DrawString(s, fuente, brocha, new PointF(cursorX, y), FormatoTipografico);
                    SizeF tam = g.MeasureString(s, fuente, PointF.Empty, FormatoTipografico);
                    cursorX += tam.Width + espaciadoPx;
                }
            }

            return tamTotal.Width;
        }

        static float MedirEspacio(Graphics g, Font fuente)
        {
            SizeF par = g.MeasureString("I I", fuente, PointF.Empty, FormatoTipografico);
            SizeF uno = g.MeasureString("I", fuente, PointF.Empty, FormatoTipografico);
            float espacio = par.Width - 2f * uno.Width;
            return espacio > 0f ? espacio : fuente.Size * 0.28f;
        }
    }
}
