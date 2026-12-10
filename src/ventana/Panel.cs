using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using XeonControl.Nucleo;

namespace XeonControl.Ventana
{
    public enum TipoZona
    {
        Ninguna,
        BotonAjustes,
        InterruptorAutomatico,
        ModoManual,
        OpcionGrafica,
        InterruptorAjuste,
        BotonVolver,
    }

    public struct ZonaPanel
    {
        public TipoZona Tipo { get; }
        public string Valor { get; }
        public int Indice { get; }

        public ZonaPanel(TipoZona tipo, string valor = "", int indice = -1)
        {
            Tipo = tipo;
            Valor = valor ?? "";
            Indice = indice;
        }

        public bool EsClicable => Tipo != TipoZona.Ninguna;

        public static readonly ZonaPanel Ninguna = new ZonaPanel(TipoZona.Ninguna);

        public override bool Equals(object obj)
        {
            if (!(obj is ZonaPanel otra)) return false;
            return Tipo == otra.Tipo && Valor == otra.Valor && Indice == otra.Indice;
        }

        public override int GetHashCode()
        {
            return ((int)Tipo * 397) ^ (Valor != null ? Valor.GetHashCode() : 0) ^ Indice;
        }
    }

    public sealed class EstadoVista
    {
        public bool AjustesAbiertos { get; set; }
        public bool TemperaturaProcesador { get; set; }
        public bool TemperaturaGrafica { get; set; }
        public ZonaPanel BajoRaton { get; set; } = ZonaPanel.Ninguna;
        public string UltimoModo { get; set; }
        public string UltimaGrafica { get; set; }
        public string AvisoOrden { get; set; }
        public long InicioAviso { get; set; }

        public bool ObtenerAjuste(int indice)
        {
            switch (indice)
            {
                case 0: return TemperaturaProcesador;
                case 1: return TemperaturaGrafica;
                default: return false;
            }
        }

        public void AlternarAjuste(int indice)
        {
            switch (indice)
            {
                case 0: TemperaturaProcesador = !TemperaturaProcesador; break;
                case 1: TemperaturaGrafica = !TemperaturaGrafica; break;
            }
        }
    }

    // Stateless GDI+ renderer and hit-tester for the Xeon Control panel and settings view.
    public static class Panel
    {
        public static readonly Modo[] ModosManuales =
        {
            Modo.Noche,
            Modo.Silencioso,
            Modo.Normal,
            Modo.Rendimiento,
            Modo.Turbo,
        };

        public static readonly string[] OpcionesGrafica = { "sola", "60", "80", "100" };
        static readonly string[] EtiquetasGrafica = { "SOLA", "60 %", "80 %", "100 %" };

        static readonly RectangleF RectIconoAjustes = new RectangleF(310f, 21.5f, 14f, 14f);
        static readonly RectangleF RectHitAjustes = new RectangleF(304f, 16f, 26f, 24f);
        static readonly RectangleF RectInterruptorAuto = new RectangleF(284f, 421f, 40f, 22f);
        static readonly RectangleF RectBotonVolver = new RectangleF(16f, 260f, 80f, 36f);

        static RectangleF RectModoManual(int indice)
        {
            float anchoCol = 308f / 5f;
            return new RectangleF(16f + indice * anchoCol, 496f, anchoCol, 38f);
        }

        static RectangleF RectBotonGrafica(int indice)
        {
            return new RectangleF(16f + indice * 78f, 726f, 74f, 28f);
        }

        static RectangleF RectInterruptorAjuste(int indice)
        {
            float y = indice == 0 ? 101f : indice == 1 ? 156f : 212f;
            return new RectangleF(284f, y, 40f, 22f);
        }

        public static ZonaPanel DetectarZona(PointF punto, bool ajustesAbiertos, float escala = 1f)
        {
            if (escala <= 0f) escala = 1f;
            PointF p = new PointF(punto.X / escala, punto.Y / escala);

            if (RectHitAjustes.Contains(p))
            {
                return new ZonaPanel(TipoZona.BotonAjustes);
            }

            if (ajustesAbiertos)
            {
                for (int i = 0; i < 3; i++)
                {
                    if (RectInterruptorAjuste(i).Contains(p))
                    {
                        return new ZonaPanel(TipoZona.InterruptorAjuste, "", i);
                    }
                }

                if (RectBotonVolver.Contains(p))
                {
                    return new ZonaPanel(TipoZona.BotonVolver);
                }

                return ZonaPanel.Ninguna;
            }

            if (RectInterruptorAuto.Contains(p))
            {
                return new ZonaPanel(TipoZona.InterruptorAutomatico);
            }

            for (int i = 0; i < ModosManuales.Length; i++)
            {
                if (RectModoManual(i).Contains(p))
                {
                    return new ZonaPanel(TipoZona.ModoManual, ModosManuales[i].Clave, i);
                }
            }

            for (int i = 0; i < OpcionesGrafica.Length; i++)
            {
                if (RectBotonGrafica(i).Contains(p))
                {
                    return new ZonaPanel(TipoZona.OpcionGrafica, OpcionesGrafica[i], i);
                }
            }

            return ZonaPanel.Ninguna;
        }

        public static void Dibujar(Graphics g, Estado estado, long segundosReloj, EstadoVista vista, float escala = 1f)
        {
            if (vista == null) vista = new EstadoVista();
            if (escala <= 0f) escala = 1f;

            GraphicsState estadoGrafico = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                if (Math.Abs(escala - 1f) > 0.001f)
                {
                    g.ScaleTransform(escala, escala);
                }

                g.Clear(Estilo.Fondo);

                using (Font fTitulo = Estilo.CrearFuente(13f, FontStyle.Bold, "Bahnschrift"))
                using (Font fReloj = Estilo.CrearFuente(12f, FontStyle.Regular, "Bahnschrift"))
                using (Font fEtiqueta = Estilo.CrearFuente(10.5f, FontStyle.Bold, "Bahnschrift SemiBold", "Bahnschrift"))
                using (Font fTempGrande = Estilo.CrearFuente(84f, FontStyle.Regular, "Bahnschrift Light SemiCondensed", "Bahnschrift SemiLight SemiConde", "Bahnschrift SemiCondensed", "Bahnschrift Light"))
                using (Font fGuiaNucleo = Estilo.CrearFuente(9.5f, FontStyle.Regular, "Bahnschrift"))
                using (Font fNotaNucleo = Estilo.CrearFuente(10f, FontStyle.Regular, "Bahnschrift"))
                using (Font fLecturaValor = Estilo.CrearFuente(17f, FontStyle.Regular, "Bahnschrift"))
                using (Font fTexto12 = Estilo.CrearFuente(12f, FontStyle.Regular, "Bahnschrift"))
                using (Font fMuesca = Estilo.CrearFuente(9.5f, FontStyle.Bold, "Bahnschrift SemiBold SemiConden", "Bahnschrift SemiBold Condensed", "Bahnschrift SemiCondensed", "Bahnschrift SemiBold"))
                using (Font fCurvaEje = Estilo.CrearFuente(9f, FontStyle.Bold, "Bahnschrift SemiBold", "Bahnschrift"))
                using (Font fGpuValores = Estilo.CrearFuente(13f, FontStyle.Bold, "Bahnschrift SemiBold", "Bahnschrift"))
                using (Font fBoton11 = Estilo.CrearFuente(11f, FontStyle.Bold, "Bahnschrift SemiBold", "Bahnschrift"))
                using (SolidBrush bTexto = new SolidBrush(Estilo.Texto))
                using (SolidBrush bBlanco = new SolidBrush(Estilo.Blanco))
                using (SolidBrush bGris = new SolidBrush(Estilo.Gris))
                using (SolidBrush bGrisNota = new SolidBrush(Estilo.GrisNota))
                using (SolidBrush bGrisNotaCentro = new SolidBrush(Estilo.GrisNotaCentro))
                using (SolidBrush bGrisMuesca = new SolidBrush(Estilo.GrisMuesca))
                using (SolidBrush bRojo = new SolidBrush(Estilo.Rojo))
                using (SolidBrush bAmbar = new SolidBrush(Estilo.Ambar))
                using (SolidBrush bVerde = new SolidBrush(Estilo.Verde))
                using (SolidBrush bPista = new SolidBrush(Estilo.Pista))
                using (SolidBrush bRegla = new SolidBrush(Estilo.Regla))
                using (SolidBrush bFondo = new SolidBrush(Estilo.Fondo))
                using (SolidBrush bFondoControl = new SolidBrush(Estilo.FondoControl))
                {
                    DibujarCabecera(g, segundosReloj, vista, fTitulo, fReloj, bTexto, bGris);

                    if (vista.AjustesAbiertos)
                    {
                        DibujarVistaAjustes(g, estado, vista, segundosReloj, fEtiqueta, fTexto12, fBoton11, bTexto, bGris, bFondo, bFondoControl);
                    }
                    else
                    {
                        DibujarVistaPanel(
                            g, estado, vista, segundosReloj,
                            fEtiqueta, fTempGrande, fGuiaNucleo, fNotaNucleo, fLecturaValor,
                            fTexto12, fMuesca, fCurvaEje, fGpuValores, fBoton11,
                            bTexto, bBlanco, bGris, bGrisNota, bGrisNotaCentro, bGrisMuesca,
                            bRojo, bAmbar, bVerde, bPista, bRegla, bFondo, bFondoControl);
                    }
                }
            }
            finally
            {
                g.Restore(estadoGrafico);
            }
        }

        static void DibujarCabecera(Graphics g, long segundosReloj, EstadoVista vista, Font fTitulo, Font fReloj, Brush bTexto, Brush bGris)
        {
            Estilo.DibujarTexto(g, "XEON CONTROL", fTitulo, bTexto, 16f, 23f, 0.22f, AlineacionTexto.Izquierda);

            string textoReloj = Presentacion.TextoReloj(segundosReloj);
            Estilo.DibujarTexto(g, textoReloj, fReloj, bGris, 298f, 23f, 0.04f, AlineacionTexto.Derecha);

            bool activo = vista.AjustesAbiertos || vista.BajoRaton.Tipo == TipoZona.BotonAjustes;
            Color colorIcono = activo ? Estilo.Texto : Estilo.Gris;
            float ox = RectIconoAjustes.X;
            float oy = RectIconoAjustes.Y;

            using (Pen pluma = new Pen(colorIcono, 1.3f))
            {
                g.DrawLine(pluma, ox + 1f, oy + 4f, ox + 7.5f, oy + 4f);
                g.DrawLine(pluma, ox + 11.5f, oy + 4f, ox + 13f, oy + 4f);
                g.DrawLine(pluma, ox + 1f, oy + 10f, ox + 2.5f, oy + 10f);
                g.DrawLine(pluma, ox + 6.5f, oy + 10f, ox + 13f, oy + 10f);
                g.DrawEllipse(pluma, ox + 9.5f - 1.7f, oy + 4f - 1.7f, 3.4f, 3.4f);
                g.DrawEllipse(pluma, ox + 4.5f - 1.7f, oy + 10f - 1.7f, 3.4f, 3.4f);
            }
        }

        static void DibujarVistaAjustes(
            Graphics g, Estado estado, EstadoVista vista, long segundosReloj,
            Font fEtiqueta, Font fTexto12, Font fBoton11,
            Brush bTexto, Brush bGris, Brush bFondo, Brush bFondoControl)
        {
            Estilo.DibujarTexto(g, "AJUSTES", fEtiqueta, bGris, 16f, 61f, 0.14f, AlineacionTexto.Izquierda);

            DibujarFilaInterruptor(
                g, "TEMPERATURA DEL PROCESADOR", "Se ve junto al reloj de Windows",
                96f, 113f, RectInterruptorAjuste(0), vista.TemperaturaProcesador,
                fEtiqueta, fTexto12, bTexto, bGris, bFondo, bFondoControl);

            DibujarFilaInterruptor(
                g, "TEMPERATURA DE LA GRÁFICA", "Se ve junto al reloj de Windows",
                151f, 169f, RectInterruptorAjuste(1), vista.TemperaturaGrafica,
                fEtiqueta, fTexto12, bTexto, bGris, bFondo, bFondoControl);

            bool? luces = estado != null ? estado.Luces : null;
            string descripcionLuces = luces.HasValue
                ? "Enciende o apaga las luces de la caja"
                : "No se encuentra el controlador de luces";
            if (DibujarAvisoOrden(g, vista, segundosReloj, fTexto12, bGris))
                descripcionLuces = "";

            DibujarFilaInterruptor(
                g, "LUCES DEL PC", descripcionLuces,
                207f, 224f, RectInterruptorAjuste(2), luces == true,
                fEtiqueta, fTexto12, bTexto, bGris, bFondo, bFondoControl);

            RectangleF rectBordeVolver = new RectangleF(RectBotonVolver.X + 0.5f, RectBotonVolver.Y + 0.5f, RectBotonVolver.Width - 1f, RectBotonVolver.Height - 1f);
            using (GraphicsPath ruta = CrearRutaRedondeada(rectBordeVolver, 4f))
            using (Pen plumaBorde = new Pen(Estilo.Regla, 1f))
            {
                g.DrawPath(plumaBorde, ruta);
            }

            Estilo.DibujarTexto(
                g, "VOLVER", fBoton11, bTexto,
                RectBotonVolver.X + RectBotonVolver.Width / 2f,
                RectBotonVolver.Y + 12.5f,
                0.10f, AlineacionTexto.Centro);
        }

        static void DibujarVistaPanel(
            Graphics g, Estado estado, EstadoVista vista, long segundosReloj,
            Font fEtiqueta, Font fTempGrande, Font fGuiaNucleo, Font fNotaNucleo, Font fLecturaValor,
            Font fTexto12, Font fMuesca, Font fCurvaEje, Font fGpuValores, Font fBoton11,
            Brush bTexto, Brush bBlanco, Brush bGris, Brush bGrisNota, Brush bGrisNotaCentro, Brush bGrisMuesca,
            Brush bRojo, Brush bAmbar, Brush bVerde, Brush bPista, Brush bRegla, Brush bFondo, Brush bFondoControl)
        {
            bool hayMotor = estado != null;
            float? cpu = hayMotor ? estado.Cpu : null;
            float[] nucleos = (hayMotor && estado.Nucleos != null) ? estado.Nucleos : new float[0];
            Modo modo = Modo.Buscar(estado?.Modo ?? vista.UltimoModo);
            string grafica = estado?.Grafica ?? vista.UltimaGrafica;

            // 1. CPU temperature section
            Estilo.DibujarTexto(g, "TEMPERATURA CPU", fEtiqueta, bGris, 170f, 61f, 0.14f, AlineacionTexto.Centro);

            Brush brochaTemp = bTexto;
            Color colorPuntoCpu = Estilo.Gris;
            string palabraEstadoCpu = "SIN MOTOR";
            if (hayMotor)
            {
                if (cpu.HasValue)
                {
                    EstadoTermico estadoCpu = Presentacion.EvaluarEstadoTermico(cpu.Value, Presentacion.LimiteCpu);
                    brochaTemp = estadoCpu == EstadoTermico.Limite ? bRojo : estadoCpu == EstadoTermico.Precaucion ? bAmbar : bTexto;
                    colorPuntoCpu = Estilo.ColorEstadoPunto(estadoCpu);
                    palabraEstadoCpu = Presentacion.TextoEstadoTermico(estadoCpu).ToUpperInvariant();
                }
                else
                {
                    palabraEstadoCpu = "--";
                }
            }

            string textoCpu = Presentacion.TextoEntero(cpu);
            SizeF tamCpu = Estilo.MedirTexto(g, textoCpu, fTempGrande, 0f);
            float xCpu = 170f - tamCpu.Width / 2f;
            float yCpu = 78f;
            Estilo.DibujarTexto(g, textoCpu, fTempGrande, brochaTemp, xCpu, yCpu, 0f, AlineacionTexto.Izquierda);
            if (cpu.HasValue)
            {
                Estilo.DibujarTexto(g, "°", fTempGrande, brochaTemp, xCpu + tamCpu.Width, yCpu, 0f, AlineacionTexto.Izquierda);
            }

            string margenCpu = Presentacion.TextoMargen(cpu, Presentacion.LimiteCpu);
            if (!DibujarAvisoOrden(g, vista, segundosReloj, fTexto12, bTexto))
                DibujarFilaEstadoTermico(g, 168f, true, colorPuntoCpu, palabraEstadoCpu, margenCpu, fEtiqueta, bTexto, bGris);

            // 2. Cores section
            Estilo.DibujarTexto(g, "NÚCLEOS", fEtiqueta, bGris, 16f, 203f, 0.14f, AlineacionTexto.Izquierda);
            Estilo.DibujarTexto(g, "LÍMITE 80°", fEtiqueta, bRojo, 324f, 203f, 0.14f, AlineacionTexto.Derecha);

            g.FillRectangle(bRojo, 16f, 222f, 308f, 1f);

            int cantidadBarras = nucleos.Length > 0 ? nucleos.Length : 18;
            int indiceCaliente = Presentacion.IndiceNucleoMasCaliente(nucleos);
            float pasoBarra = (278f + 4f) / cantidadBarras;

            for (int i = 0; i < cantidadBarras; i++)
            {
                int x0 = 16 + (int)Math.Round(i * pasoBarra, MidpointRounding.AwayFromZero);
                int x1 = 16 + (int)Math.Round((i + 1) * pasoBarra, MidpointRounding.AwayFromZero) - 4;
                int anchoBarra = Math.Max(1, x1 - x0);

                g.FillRectangle(bPista, x0, 223, anchoBarra, 51);

                if (i < nucleos.Length)
                {
                    float tempNucleo = nucleos[i];
                    float fraccion = Presentacion.FraccionBarraNucleo(tempNucleo);
                    int altoLleno = Math.Max(2, (int)Math.Round(51f * fraccion, MidpointRounding.AwayFromZero));
                    int yLleno = 274 - altoLleno;

                    EstadoTermico estNucleo = Presentacion.EvaluarEstadoTermico(tempNucleo, Presentacion.LimiteCpu);
                    Color tono = Estilo.ColorTonoNucleo(estNucleo);
                    Color colorBarra = (i == indiceCaliente) ? tono : Estilo.Mezclar(tono, Estilo.Pista, 0.55f);

                    using (SolidBrush brochaBarra = new SolidBrush(colorBarra))
                    {
                        g.FillRectangle(brochaBarra, x0, yLleno, anchoBarra, altoLleno);
                    }
                }
            }

            using (SolidBrush brochaGuia = new SolidBrush(Estilo.GuiaNucleos))
            {
                g.FillRectangle(brochaGuia, 16f, 244f, 278f, 1f);
                g.FillRectangle(brochaGuia, 16f, 264f, 278f, 1f);
            }
            Estilo.DibujarTexto(g, "60°", fGuiaNucleo, bGris, 324f, 240f, 0.06f, AlineacionTexto.Derecha);
            Estilo.DibujarTexto(g, "40°", fGuiaNucleo, bGris, 324f, 260f, 0.06f, AlineacionTexto.Derecha);

            Estilo.DibujarTexto(g, "01", fNotaNucleo, bGrisNota, 16f, 284f, 0.10f, AlineacionTexto.Izquierda);
            string notaMax = nucleos.Length > 0 ? Presentacion.TextoNucleoMasCaliente(nucleos).ToUpperInvariant() : "--";
            Estilo.DibujarTexto(g, notaMax, fNotaNucleo, bGrisNotaCentro, 155f, 284f, 0.10f, AlineacionTexto.Centro);
            string notaTotal = (nucleos.Length > 0 ? nucleos.Length : 18).ToString("00", CultureInfo.InvariantCulture);
            Estilo.DibujarTexto(g, notaTotal, fNotaNucleo, bGrisNota, 294f, 284f, 0.10f, AlineacionTexto.Derecha);

            // 3. Readings block (USO, VENTILADORES, GIRO)
            g.FillRectangle(bRegla, 16f, 315f, 308f, 1f);
            g.FillRectangle(bRegla, 16f, 393f, 308f, 1f);
            g.FillRectangle(bRegla, 119f, 328f, 1f, 53f);
            g.FillRectangle(bRegla, 221f, 328f, 1f, 53f);

            Estilo.DibujarTexto(g, "USO", fEtiqueta, bGris, 67f, 328f, 0.14f, AlineacionTexto.Centro);
            Estilo.DibujarTexto(g, "VENTILADORES", fEtiqueta, bGris, 170f, 328f, 0.14f, AlineacionTexto.Centro);
            Estilo.DibujarTexto(g, "GIRO", fEtiqueta, bGris, 272.5f, 328f, 0.14f, AlineacionTexto.Centro);

            Estilo.DibujarTexto(g, Presentacion.TextoPorcentaje(hayMotor ? estado.Uso : null), fLecturaValor, bTexto, 67f, 350f, 0f, AlineacionTexto.Centro);
            Estilo.DibujarTexto(g, Presentacion.TextoPorcentaje(hayMotor ? estado.Ventilador : null), fLecturaValor, bTexto, 170f, 350f, 0f, AlineacionTexto.Centro);
            Estilo.DibujarTexto(g, Presentacion.TextoRpm(hayMotor ? estado.Rpm : null), fLecturaValor, bTexto, 272.5f, 350f, 0f, AlineacionTexto.Centro);

            g.FillRectangle(bRegla, 136f, 379f, 69f, 2f);
            if (hayMotor && estado.Ventilador.HasValue)
            {
                float pctFan = Math.Max(0f, Math.Min(100f, estado.Ventilador.Value)) / 100f;
                float anchoFan = 69f * pctFan;
                if (anchoFan > 0f)
                {
                    g.FillRectangle(bTexto, 136f, 379f, anchoFan, 2f);
                }
            }

            // 4. Automático switch row
            bool esAuto = modo == Modo.Automatico;
            DibujarFilaInterruptor(
                g, "AUTOMÁTICO", "Se regula solo según la temperatura",
                416f, 434f, RectInterruptorAuto, esAuto,
                fEtiqueta, fTexto12, bTexto, bGris, bFondo, bFondoControl);

            // 5. Manual line & ruler
            string tituloManual = Presentacion.TituloManual(modo).ToUpperInvariant();
            string descManual = Presentacion.DescripcionManual(modo);
            float anchoTituloManual = Estilo.DibujarTexto(g, tituloManual, fEtiqueta, bTexto, 16f, 474f, 0.14f, AlineacionTexto.Izquierda);
            Estilo.DibujarTexto(g, descManual, fTexto12, bGris, 16f + anchoTituloManual + 6f, 473f, 0f, AlineacionTexto.Izquierda);

            using (SolidBrush bLineaMuesca = new SolidBrush(Estilo.LineaMuesca))
            {
                g.FillRectangle(bLineaMuesca, 46f, 505f, 247f, 1f);
            }

            for (int i = 0; i < ModosManuales.Length; i++)
            {
                Modo m = ModosManuales[i];
                float cx = (float)Math.Round(16f + (i + 0.5f) * (308f / 5f), MidpointRounding.AwayFromZero);
                bool seleccionado = modo == m;
                bool hover = vista.BajoRaton.Tipo == TipoZona.ModoManual && vista.BajoRaton.Indice == i;

                if (seleccionado)
                {
                    g.FillEllipse(bRojo, cx - 5f, 501f, 10f, 10f);
                }
                else
                {
                    Brush brochaTick = hover ? bTexto : bGrisMuesca;
                    g.FillRectangle(brochaTick, cx, 501f, 1f, 10f);
                }

                Brush brochaEtiqueta = seleccionado ? bTexto : bGrisMuesca;
                Estilo.DibujarTexto(g, m.Nombre.ToUpperInvariant(), fMuesca, brochaEtiqueta, cx, 523f, 0.08f, AlineacionTexto.Centro);
            }

            // 6. Curve plot
            Estilo.DibujarTexto(g, "CURVA", fEtiqueta, bGris, 16f, 557f, 0.14f, AlineacionTexto.Izquierda);
            Estilo.DibujarTexto(g, modo != null ? Presentacion.TextoCurva(modo).ToUpperInvariant() : "--", fEtiqueta, bTexto, 324f, 557f, 0.14f, AlineacionTexto.Derecha);

            DibujarCurva(g, modo, estado, fCurvaEje, bTexto, bGris, bRojo, bRegla);

            // 7. Graphics card block
            g.FillRectangle(bRegla, 16f, 655f, 308f, 1f);

            float anchoGrafica = Estilo.DibujarTexto(g, "GRÁFICA", fEtiqueta, bTexto, 16f, 680f, 0.14f, AlineacionTexto.Izquierda);
            Estilo.DibujarTexto(g, grafica != null ? Presentacion.TextoEstadoGrafica(grafica) : "--", fTexto12, bGris, 16f + anchoGrafica + 8f, 678f, 0f, AlineacionTexto.Izquierda);

            string txtGpuRpm = Presentacion.TextoRpm(hayMotor ? estado.GpuRpm : null);
            string txtGpuUso = Presentacion.TextoPorcentaje(hayMotor ? estado.GpuUso : null);
            string txtGpuTemp = Presentacion.TextoGrados(hayMotor ? estado.Gpu : null);

            float xDerechaGpu = 324f;
            float wRpm = Estilo.DibujarTexto(g, txtGpuRpm, fGpuValores, bTexto, xDerechaGpu, 677f, 0f, AlineacionTexto.Derecha);
            xDerechaGpu -= wRpm + 10f;
            float wUso = Estilo.DibujarTexto(g, txtGpuUso, fGpuValores, bTexto, xDerechaGpu, 677f, 0f, AlineacionTexto.Derecha);
            xDerechaGpu -= wUso + 10f;
            Estilo.DibujarTexto(g, txtGpuTemp, fGpuValores, bTexto, xDerechaGpu, 677f, 0f, AlineacionTexto.Derecha);

            float? gpu = hayMotor ? estado.Gpu : null;
            Color colorPuntoGpu = Estilo.Gris;
            string palabraEstadoGpu = "SIN MOTOR";
            if (hayMotor)
            {
                if (gpu.HasValue)
                {
                    EstadoTermico estGpu = Presentacion.EvaluarEstadoTermico(gpu.Value, Presentacion.LimiteGrafica);
                    colorPuntoGpu = Estilo.ColorEstadoPunto(estGpu);
                    palabraEstadoGpu = Presentacion.TextoEstadoTermico(estGpu).ToUpperInvariant();
                }
                else
                {
                    palabraEstadoGpu = "--";
                }
            }
            string margenGpu = Presentacion.TextoMargen(gpu, Presentacion.LimiteGrafica);
            DibujarFilaEstadoTermico(g, 704f, false, colorPuntoGpu, palabraEstadoGpu, margenGpu, fEtiqueta, bTexto, bGris);

            for (int i = 0; i < OpcionesGrafica.Length; i++)
            {
                RectangleF rectBtn = RectBotonGrafica(i);
                RectangleF rectBorde = new RectangleF(rectBtn.X + 0.5f, rectBtn.Y + 0.5f, rectBtn.Width - 1f, rectBtn.Height - 1f);
                bool activo = grafica == OpcionesGrafica[i];

                using (GraphicsPath rutaBtn = CrearRutaRedondeada(rectBorde, 4f))
                {
                    if (activo)
                    {
                        g.FillPath(bFondoControl, rutaBtn);
                    }

                    Color colorBorde = activo ? Estilo.TickCurva : Estilo.Regla;
                    using (Pen plumaBorde = new Pen(colorBorde, 1f))
                    {
                        g.DrawPath(plumaBorde, rutaBtn);
                    }
                }

                Brush brochaBtn = activo ? bBlanco : bGris;
                Estilo.DibujarTexto(
                    g, EtiquetasGrafica[i], fBoton11, brochaBtn,
                    rectBtn.X + rectBtn.Width / 2f,
                    rectBtn.Y + 8.5f,
                    0.10f, AlineacionTexto.Centro);
            }
        }

        static bool DibujarAvisoOrden(Graphics g, EstadoVista vista, long segundosReloj, Font fuente, Brush brocha)
        {
            long edad = segundosReloj - vista.InicioAviso;
            if (string.IsNullOrEmpty(vista.AvisoOrden) || edad < 0 || edad >= 10) return false;

            RectangleF fila = vista.AjustesAbiertos
                ? new RectangleF(16f, 224f, 260f, 18f)
                : new RectangleF(16f, 168f, 308f, 18f);
            float ancho = Estilo.MedirTexto(g, vista.AvisoOrden, fuente, 0f).Width;
            float x = fila.X;
            if (ancho > fila.Width)
            {
                // Scroll long reasons on the existing clock, holding both ends for a tick.
                float avance = Math.Max(0f, Math.Min(1f, (edad - 1) / 7f));
                x -= avance * (ancho - fila.Width);
            }
            else if (!vista.AjustesAbiertos)
            {
                x += (fila.Width - ancho) / 2f;
            }

            GraphicsState anterior = g.Save();
            g.SetClip(fila, CombineMode.Intersect);
            Estilo.DibujarTexto(g, vista.AvisoOrden, fuente, brocha, x, fila.Y);
            g.Restore(anterior);
            return true;
        }

        static void DibujarFilaEstadoTermico(
            Graphics g, float yTexto, bool centrado,
            Color colorPunto, string palabraEstado, string textoMargen,
            Font fEtiqueta, Brush bTexto, Brush bGris)
        {
            SizeF tamEstado = Estilo.MedirTexto(g, palabraEstado, fEtiqueta, 0.14f);
            SizeF tamEtiquetaMargen = Estilo.MedirTexto(g, "MARGEN", fEtiqueta, 0.14f);
            SizeF tamValorMargen = Estilo.MedirTexto(g, textoMargen, fEtiqueta, 0.14f);

            float anchoTotal = 7f + 8f + tamEstado.Width + 18f + tamEtiquetaMargen.Width + 18f + tamValorMargen.Width;
            float x = centrado ? (170f - anchoTotal / 2f) : 16f;

            using (SolidBrush bPunto = new SolidBrush(colorPunto))
            {
                g.FillEllipse(bPunto, x, yTexto + 0.5f, 7f, 7f);
            }

            x += 15f;
            Estilo.DibujarTexto(g, palabraEstado, fEtiqueta, bTexto, x, yTexto, 0.14f, AlineacionTexto.Izquierda);
            x += tamEstado.Width + 18f;
            Estilo.DibujarTexto(g, "MARGEN", fEtiqueta, bGris, x, yTexto, 0.14f, AlineacionTexto.Izquierda);
            x += tamEtiquetaMargen.Width + 18f;
            Estilo.DibujarTexto(g, textoMargen, fEtiqueta, bTexto, x, yTexto, 0.14f, AlineacionTexto.Izquierda);
        }

        static void DibujarFilaInterruptor(
            Graphics g, string titulo, string subtitulo,
            float yTitulo, float ySubtitulo, RectangleF rectSw, bool encendido,
            Font fEtiqueta, Font fTexto12, Brush bTexto, Brush bGris, Brush bFondo, Brush bFondoControl)
        {
            Estilo.DibujarTexto(g, titulo, fEtiqueta, bTexto, 16f, yTitulo, 0.14f, AlineacionTexto.Izquierda);
            Estilo.DibujarTexto(g, subtitulo, fTexto12, bGris, 16f, ySubtitulo, 0f, AlineacionTexto.Izquierda);

            using (GraphicsPath rutaFondo = CrearRutaRedondeada(rectSw, 4f))
            {
                g.FillPath(encendido ? bTexto : bFondoControl, rutaFondo);
            }

            float xPerilla = encendido ? (rectSw.X + 22f) : (rectSw.X + 4f);
            RectangleF rectPerilla = new RectangleF(xPerilla, rectSw.Y + 4f, 14f, 14f);
            using (GraphicsPath rutaPerilla = CrearRutaRedondeada(rectPerilla, 2f))
            {
                g.FillPath(encendido ? bFondo : bGris, rutaPerilla);
            }
        }

        static void DibujarCurva(
            Graphics g, Modo modo, Estado estado,
            Font fCurvaEje, Brush bTexto, Brush bGris, Brush bRojo, Brush bRegla)
        {
            const float ox = 16f;
            const float oy = 577f;
            const float yBase = oy + 46f; // 623

            float CX(float t)
            {
                float tc = Math.Max(30f, Math.Min(90f, t));
                return ox + (tc - 30f) / 60f * 308f;
            }

            float CY(float pct)
            {
                return yBase - pct * 0.4f;
            }

            g.FillRectangle(bRegla, ox, yBase, 308f, 1f);

            int[] marcas = { 30, 40, 50, 60, 70, 90 };
            using (Pen plumaTick = new Pen(Estilo.TickCurva, 1f))
            {
                for (int i = 0; i < marcas.Length; i++)
                {
                    int t = marcas[i];
                    float x = CX(t);
                    g.DrawLine(plumaTick, x, yBase, x, oy + 50f);

                    AlineacionTexto alin = t == 30 ? AlineacionTexto.Izquierda : t == 90 ? AlineacionTexto.Derecha : AlineacionTexto.Centro;
                    Estilo.DibujarTexto(g, t.ToString(CultureInfo.InvariantCulture) + "°", fCurvaEje, bGris, x, oy + 51f, 0.06f, alin);
                }
            }

            float x80 = CX(80f);
            using (Pen plumaRoja = new Pen(Estilo.Rojo, 1f))
            {
                g.DrawLine(plumaRoja, x80, oy + 2f, x80, oy + 50f);
            }
            Estilo.DibujarTexto(g, "80°", fCurvaEje, bRojo, x80, oy + 51f, 0.06f, AlineacionTexto.Centro);

            if (modo == null) return;
            float[] temperaturasCurva = { 30f, modo.HastaTemperatura, modo.EnTemperatura, 90f };
            PointF[] puntos = new PointF[temperaturasCurva.Length];
            for (int i = 0; i < temperaturasCurva.Length; i++)
            {
                float t = temperaturasCurva[i];
                puntos[i] = new PointF(CX(t), CY(modo.Porcentaje(t)));
            }

            using (Pen plumaCurva = new Pen(Estilo.Gris, 1.5f))
            {
                plumaCurva.LineJoin = LineJoin.Round;
                g.DrawLines(plumaCurva, puntos);
            }

            bool seguridad = estado?.Seguridad == true;
            float? cpu = estado?.Cpu;
            float? pedido = estado?.Pedido;
            bool hayTemperatura = Regulador.TemperaturaValida(cpu);
            float px = hayTemperatura ? CX(cpu.Value) : CX(90f);
            if (seguridad)
            {
                Estilo.DibujarTexto(g, "Protección 100 %", fCurvaEje, bRojo, px, oy - 7f, 0f,
                    px < 170f ? AlineacionTexto.Izquierda : AlineacionTexto.Derecha);
            }
            if (hayTemperatura && pedido >= 0f && pedido <= 100f)
            {
                float py = CY(pedido.Value);

                using (Pen plumaGuia = new Pen(Estilo.GuiaCurva, 1f))
                {
                    plumaGuia.DashPattern = new[] { 2f, 2f };
                    g.DrawLine(plumaGuia, px, py, px, yBase);
                }

                g.FillEllipse(seguridad ? bRojo : bTexto, px - 3.5f, py - 3.5f, 7f, 7f);
            }
        }

        static GraphicsPath CrearRutaRedondeada(RectangleF rect, float radio)
        {
            GraphicsPath ruta = new GraphicsPath();
            if (radio <= 0f)
            {
                ruta.AddRectangle(rect);
                return ruta;
            }

            float d = radio * 2f;
            ruta.AddArc(rect.X, rect.Y, d, d, 180f, 90f);
            ruta.AddArc(rect.Right - d, rect.Y, d, d, 270f, 90f);
            ruta.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
            ruta.AddArc(rect.X, rect.Bottom - d, d, d, 90f, 90f);
            ruta.CloseFigure();
            return ruta;
        }
    }
}
