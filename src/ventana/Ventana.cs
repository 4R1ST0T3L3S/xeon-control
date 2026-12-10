using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using XeonControl.Nucleo;

namespace XeonControl.Ventana
{
    // Main borderless tray pop-up form that polls the engine and dispatches user commands.
    public sealed class Ventana : Form
    {
        public const string TituloVentana = "Xeon Control";
        public const int MensajeMostrarPanel = 0x8001;

        const string NombreTuberia = "XeonControl";
        const int TiempoEsperaTuberiaMs = 600;
        const int MargenPantallaBase = 12;
        const int IntervaloVisibleMs = 1000;
        const int IntervaloOcultoMs = 2000;
        const int RetrasoPromocionBandejaMs = 2000;
        const ulong IgnorarClicTrasFocoMs = 250UL;
        const string ClaveRegistroIconosBandeja = @"Control Panel\NotifyIconSettings";
        const string SufijoEjecutableVentana = @"\XeonControl.Ventana.exe";

        static readonly Color ColorFondoMenu = Color.FromArgb(0x19, 0x1B, 0x1F);
        static readonly Color ColorTextoMenu = Color.FromArgb(0xE6, 0xE8, 0xEA);
        static readonly Color ColorFilaResaltada = Color.FromArgb(0x2F, 0x34, 0x3B);
        static readonly Color ColorSeparadorMenu = Color.FromArgb(0x2C, 0x30, 0x36);

        readonly EstadoVista vista = new EstadoVista();
        readonly Queue<Func<string>> ordenes = new Queue<Func<string>>();
        readonly AjustesVentana ajustesVentana;
        readonly System.Windows.Forms.Timer temporizador;
        readonly System.Windows.Forms.Timer temporizadorPromocion;
        readonly NotifyIcon iconoBandeja;
        readonly ContextMenuStrip menuBandeja;
        readonly ToolStripMenuItem[] itemsModo;
        readonly Icon iconoNativo;
        readonly int ladoIcono;

        NotifyIcon iconoBandejaCpu;
        Icon iconoCpu;
        IntPtr asaIconoCpu;
        string textoIconoCpu;
        Color colorIconoCpu;

        NotifyIcon iconoBandejaGpu;
        Icon iconoGpu;
        IntPtr asaIconoGpu;
        string textoIconoGpu;
        Color colorIconoGpu;

        Estado estadoActual;
        string ultimoModoManual = Modo.Normal.Clave;
        Task<Estado> consultaPendiente;
        bool enviandoOrden;
        float escala = 1f;
        bool permitirMostrar;
        bool saliendo;
        ulong marcaOcultoPorFocoMs;

        [DllImport("kernel32.dll")]
        static extern ulong GetTickCount64();

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindow(string clase, string titulo);

        [DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr ventana);

        public Ventana(bool iniciarOculta = false)
        {
            permitirMostrar = !iniciarOculta;

            ajustesVentana = AjustesVentana.Cargar();
            vista.TemperaturaProcesador = ajustesVentana.TrayCpu;
            vista.TemperaturaGrafica = ajustesVentana.TrayGpu;
            ultimoModoManual = ajustesVentana.UltimoManual;

            Text = TituloVentana;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Estilo.Fondo;
            DoubleBuffered = true;

            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);

            Size tamanoChico = SystemInformation.SmallIconSize;
            ladoIcono = Math.Max(16, Math.Min(tamanoChico.Width, tamanoChico.Height));
            iconoNativo = Icono.CrearIcono(ladoIcono);
            Icon = iconoNativo;

            menuBandeja = new ContextMenuStrip
            {
                Renderer = new PintorMenu(),
                ShowImageMargin = true,
                BackColor = ColorFondoMenu,
                ForeColor = ColorTextoMenu,
            };

            itemsModo = new ToolStripMenuItem[Modo.Todos.Count];
            for (int i = 0; i < Modo.Todos.Count; i++)
            {
                Modo modo = Modo.Todos[i];
                string clave = modo.Clave;
                var item = new ToolStripMenuItem(modo.Nombre)
                {
                    Tag = clave,
                    ForeColor = ColorTextoMenu,
                };
                item.Click += (s, e) => EncolarOrden(() => "modo " + clave);
                itemsModo[i] = item;
                menuBandeja.Items.Add(item);
            }

            menuBandeja.Items.Add(new ToolStripSeparator());

            var itemAbrir = new ToolStripMenuItem("Abrir") { ForeColor = ColorTextoMenu };
            itemAbrir.Click += (s, e) => MostrarPanel();
            menuBandeja.Items.Add(itemAbrir);

            var itemSalir = new ToolStripMenuItem("Salir") { ForeColor = ColorTextoMenu };
            itemSalir.Click += (s, e) => Salir();
            menuBandeja.Items.Add(itemSalir);

            menuBandeja.Opening += (s, e) => ActualizarChecksMenu();

            temporizadorPromocion = new System.Windows.Forms.Timer
            {
                Interval = RetrasoPromocionBandejaMs,
            };
            temporizadorPromocion.Tick += AlTemporizadorPromocion;

            iconoBandeja = new NotifyIcon
            {
                Icon = iconoNativo,
                ContextMenuStrip = menuBandeja,
                Visible = true,
            };
            iconoBandeja.MouseClick += AlClicIconoBandeja;
            ProgramarPromocionBandeja();
            ActualizarBandeja();

            temporizador = new System.Windows.Forms.Timer
            {
                Interval = iniciarOculta ? IntervaloOcultoMs : IntervaloVisibleMs,
            };
            temporizador.Tick += AlTemporizador;

            // Create the native window handle immediately so single-instance discovery and background polling work when starting hidden.
            IntPtr _ = Handle;
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!permitirMostrar)
            {
                value = false;
                if (!IsHandleCreated)
                {
                    CreateHandle();
                }
            }

            base.SetVisibleCore(value);

            if (temporizador != null)
            {
                ActualizarIntervaloTemporizador();
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);

            try
            {
                int preferenciaEsquinas = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(Handle, 33, ref preferenciaEsquinas, sizeof(int));
            }
            catch
            {
                // Ignore DWM errors on older Windows builds.
            }

            ActualizarEscalaYPosicion();
            _ = ConsultarEstado();
            if (!temporizador.Enabled)
            {
                temporizador.Start();
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SetForegroundWindow(Handle);
            Activate();
            Focus();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (Visible && !saliendo)
            {
                OcultarPanel(true);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!saliendo && e.CloseReason != CloseReason.WindowsShutDown && e.CloseReason != CloseReason.TaskManagerClosing)
            {
                e.Cancel = true;
                OcultarPanel(false);
                return;
            }

            base.OnFormClosing(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == MensajeMostrarPanel)
            {
                MostrarPanel();
                return;
            }

            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                temporizador.Stop();
                temporizador.Dispose();
                temporizadorPromocion.Stop();
                temporizadorPromocion.Dispose();
                QuitarIconoTemperatura(ref iconoBandejaCpu, ref iconoCpu, ref asaIconoCpu, ref textoIconoCpu, ref colorIconoCpu);
                QuitarIconoTemperatura(ref iconoBandejaGpu, ref iconoGpu, ref asaIconoGpu, ref textoIconoGpu, ref colorIconoGpu);
                iconoBandeja.Visible = false;
                iconoBandeja.Dispose();
                menuBandeja.Dispose();
                iconoNativo.Dispose();
            }
            base.Dispose(disposing);
        }

        public void MostrarPanel()
        {
            permitirMostrar = true;
            ActualizarEscalaYPosicion();
            if (!Visible)
            {
                Show();
            }
            WindowState = FormWindowState.Normal;
            TopMost = true;
            BringToFront();
            SetForegroundWindow(Handle);
            Activate();
            Focus();
            ActualizarIntervaloTemporizador();
            _ = ConsultarEstado();
            Invalidate();
        }

        void OcultarPanel(bool porPerdidaDeFoco)
        {
            if (porPerdidaDeFoco)
            {
                marcaOcultoPorFocoMs = GetTickCount64();
            }
            if (Visible)
            {
                Hide();
            }
            ActualizarIntervaloTemporizador();
        }

        void Salir()
        {
            saliendo = true;
            temporizadorPromocion.Stop();
            QuitarIconoTemperatura(ref iconoBandejaCpu, ref iconoCpu, ref asaIconoCpu, ref textoIconoCpu, ref colorIconoCpu);
            QuitarIconoTemperatura(ref iconoBandejaGpu, ref iconoGpu, ref asaIconoGpu, ref textoIconoGpu, ref colorIconoGpu);
            iconoBandeja.Visible = false;
            Close();
            Application.Exit();
        }

        void AlClicIconoBandeja(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;

            if (Visible)
            {
                OcultarPanel(false);
                return;
            }

            ulong ahora = GetTickCount64();
            if (marcaOcultoPorFocoMs != 0 && (ahora - marcaOcultoPorFocoMs) < IgnorarClicTrasFocoMs)
            {
                return;
            }

            MostrarPanel();
        }

        void ActualizarIntervaloTemporizador()
        {
            int deseado = Visible ? IntervaloVisibleMs : IntervaloOcultoMs;
            if (temporizador.Interval != deseado)
            {
                temporizador.Interval = deseado;
            }
        }

        void ActualizarEscalaYPosicion()
        {
            IntPtr barra = FindWindow("Shell_TrayWnd", null);
            Rectangle area = (barra == IntPtr.Zero ? Screen.PrimaryScreen : Screen.FromHandle(barra)).WorkingArea;
            float dpi = 0f;
            try
            {
                dpi = GetDpiForWindow(barra != IntPtr.Zero ? barra : Handle);
            }
            catch (EntryPointNotFoundException)
            {
                // Older Windows versions expose DPI through the device context.
            }
            if (dpi <= 0f)
            {
                using (Graphics g = CreateGraphics()) dpi = g.DpiX > 0f ? g.DpiX : 96f;
            }

            escala = dpi / 96f;
            int alto = (int)Math.Round(Estilo.AltoBase * escala, MidpointRounding.AwayFromZero);
            if (alto > area.Height)
            {
                alto = area.Height;
                escala = alto / (float)Estilo.AltoBase;
            }
            int ancho = (int)Math.Round(Estilo.AnchoBase * escala, MidpointRounding.AwayFromZero);
            int margen = (int)Math.Round(MargenPantallaBase * escala, MidpointRounding.AwayFromZero);
            Bounds = new Rectangle(Math.Max(area.Left, area.Right - ancho - margen),
                Math.Max(area.Top, area.Bottom - alto - margen), ancho, alto);
        }

        void AlTemporizador(object sender, EventArgs e)
        {
            ActualizarIntervaloTemporizador();
            _ = ConsultarEstado();
            if (Visible)
            {
                Invalidate();
            }
        }

        // A post-command read supersedes a poll that may still carry the previous state.
        async Task ConsultarEstado(bool trasOrden = false)
        {
            if (saliendo || IsDisposed || (!trasOrden && consultaPendiente != null)) return;
            Task<Estado> consulta = Task.Run(LeerEstado);
            consultaPendiente = consulta;
            Estado nuevo = await consulta;
            if (consultaPendiente != consulta) return;
            consultaPendiente = null;
            if (!saliendo && !IsDisposed) AplicarEstadoRecibido(nuevo);
        }

        // Resolve each toggle on the UI thread after reading back the preceding command.
        async void EncolarOrden(Func<string> prepararOrden)
        {
            if (saliendo || IsDisposed) return;
            ordenes.Enqueue(prepararOrden);
            if (enviandoOrden) return;
            enviandoOrden = true;
            try
            {
                while (ordenes.Count > 0 && !saliendo && !IsDisposed)
                {
                    Func<string> siguiente = ordenes.Dequeue();
                    string orden = siguiente();
                    if (orden == null) continue;
                    await EnviarOrden(orden);
                    await ConsultarEstado(trasOrden: true);
                }
            }
            finally
            {
                enviandoOrden = false;
            }
        }

        static Estado LeerEstado()
        {
            try
            {
                return Estado.DeTexto(ClienteTuberia.Pedir(NombreTuberia, "estado", TiempoEsperaTuberiaMs));
            }
            catch
            {
                return null;
            }
        }

        async Task EnviarOrden(string orden)
        {
            int espera = orden.StartsWith("luces ", StringComparison.Ordinal) ? 2000 : TiempoEsperaTuberiaMs;
            string respuesta;
            try
            {
                respuesta = await Task.Run(() => ClienteTuberia.Pedir(NombreTuberia, orden, espera));
            }
            catch (Exception ex)
            {
                MostrarAviso("Sin respuesta del motor: " + ex.GetBaseException().Message);
                return;
            }

            if (ClienteTuberia.ClasificarOrden(respuesta) != ResultadoOrden.Aceptada)
                MostrarAviso(string.IsNullOrWhiteSpace(respuesta) ? "Sin respuesta del motor" : respuesta);
        }

        void MostrarAviso(string texto)
        {
            if (saliendo || IsDisposed) return;
            vista.AvisoOrden = texto;
            vista.InicioAviso = (long)(GetTickCount64() / 1000UL);
            Invalidate();
        }

        void AplicarEstadoRecibido(Estado nuevo)
        {
            estadoActual = nuevo;
            if (nuevo != null)
            {
                vista.UltimoModo = nuevo.Modo;
                vista.UltimaGrafica = nuevo.Grafica;
                if (AjustesVentana.ModoManualValido(nuevo.Modo) && nuevo.Modo != ultimoModoManual)
                {
                    ultimoModoManual = nuevo.Modo;
                    GuardarPreferenciasVentana();
                }
            }
            ActualizarBandeja();
            if (Visible)
            {
                Invalidate();
            }
        }

        void ActualizarBandeja()
        {
            ActualizarChecksMenu();
            if (iconoBandeja != null)
            {
                iconoBandeja.Text = FormatearTextoBandeja(estadoActual);
            }

            float? cpu = estadoActual != null ? estadoActual.Cpu : null;
            float? gpu = estadoActual != null ? estadoActual.Gpu : null;

            ActualizarIconoTemperatura(
                vista.TemperaturaProcesador,
                "CPU",
                "Procesador",
                cpu,
                Presentacion.LimiteCpu,
                ref iconoBandejaCpu,
                ref iconoCpu,
                ref asaIconoCpu,
                ref textoIconoCpu,
                ref colorIconoCpu);

            ActualizarIconoTemperatura(
                vista.TemperaturaGrafica,
                "GPU",
                "Gráfica",
                gpu,
                Presentacion.LimiteGrafica,
                ref iconoBandejaGpu,
                ref iconoGpu,
                ref asaIconoGpu,
                ref textoIconoGpu,
                ref colorIconoGpu);
        }

        void ActualizarIconoTemperatura(
            bool activo,
            string etiqueta,
            string nombreTooltip,
            float? temperatura,
            float limite,
            ref NotifyIcon notificador,
            ref Icon iconoActual,
            ref IntPtr asaActual,
            ref string textoDibujado,
            ref Color colorDibujado)
        {
            if (!activo)
            {
                QuitarIconoTemperatura(ref notificador, ref iconoActual, ref asaActual, ref textoDibujado, ref colorDibujado);
                return;
            }

            bool recienCreado = false;
            if (notificador == null)
            {
                notificador = new NotifyIcon
                {
                    ContextMenuStrip = menuBandeja,
                };
                notificador.MouseClick += AlClicIconoBandeja;
                recienCreado = true;
            }

            string nuevoTexto = IconoTemperatura.FormatearValor(temperatura);
            Color nuevoColor = IconoTemperatura.ResolverColor(temperatura, limite);

            if (recienCreado ||
                iconoActual == null ||
                !string.Equals(textoDibujado, nuevoTexto, StringComparison.Ordinal) ||
                colorDibujado.ToArgb() != nuevoColor.ToArgb())
            {
                using (Bitmap bmp = IconoTemperatura.Dibujar(ladoIcono, etiqueta, temperatura, limite))
                {
                    IntPtr nuevaAsa = bmp.GetHicon();
                    Icon nuevoIcono = Icon.FromHandle(nuevaAsa);
                    notificador.Icon = nuevoIcono;
                    LiberarIconoTemperatura(ref iconoActual, ref asaActual);
                    iconoActual = nuevoIcono;
                    asaActual = nuevaAsa;
                    textoDibujado = nuevoTexto;
                    colorDibujado = nuevoColor;
                }
            }

            string nuevoTooltip = nombreTooltip + " " + Presentacion.TextoGrados(temperatura);
            if (!string.Equals(notificador.Text, nuevoTooltip, StringComparison.Ordinal))
            {
                notificador.Text = nuevoTooltip;
            }

            if (recienCreado)
            {
                notificador.Visible = true;
                ProgramarPromocionBandeja();
            }
        }

        void QuitarIconoTemperatura(
            ref NotifyIcon notificador,
            ref Icon iconoActual,
            ref IntPtr asaActual,
            ref string textoDibujado,
            ref Color colorDibujado)
        {
            if (notificador != null)
            {
                notificador.MouseClick -= AlClicIconoBandeja;
                notificador.Visible = false;
                notificador.Icon = null;
                notificador.Dispose();
                notificador = null;
            }

            LiberarIconoTemperatura(ref iconoActual, ref asaActual);
            textoDibujado = null;
            colorDibujado = Color.Empty;
        }

        static void LiberarIconoTemperatura(ref Icon icono, ref IntPtr asa)
        {
            if (icono != null)
            {
                icono.Dispose();
                icono = null;
            }

            if (asa != IntPtr.Zero)
            {
                DestroyIcon(asa);
                asa = IntPtr.Zero;
            }
        }

        void ProgramarPromocionBandeja()
        {
            if (saliendo || temporizadorPromocion == null) return;
            temporizadorPromocion.Stop();
            temporizadorPromocion.Start();
        }

        void AlTemporizadorPromocion(object sender, EventArgs e)
        {
            temporizadorPromocion.Stop();
            PromoverIconosBandeja();
        }

        static void PromoverIconosBandeja()
        {
            try
            {
                using (RegistryKey raiz = Registry.CurrentUser.OpenSubKey(ClaveRegistroIconosBandeja, false))
                {
                    if (raiz == null) return;
                    string[] subcadenas = raiz.GetSubKeyNames();
                    for (int i = 0; i < subcadenas.Length; i++)
                    {
                        try
                        {
                            bool promover = false;
                            using (RegistryKey lectura = raiz.OpenSubKey(subcadenas[i], false))
                            {
                                if (lectura == null) continue;
                                string ruta = lectura.GetValue("ExecutablePath") as string;
                                if (!string.IsNullOrEmpty(ruta) &&
                                    ruta.EndsWith(SufijoEjecutableVentana, StringComparison.OrdinalIgnoreCase) &&
                                    lectura.GetValue("IsPromoted") == null)
                                {
                                    promover = true;
                                }
                            }

                            if (promover)
                            {
                                using (RegistryKey escritura = raiz.OpenSubKey(subcadenas[i], true))
                                {
                                    if (escritura != null && escritura.GetValue("IsPromoted") == null)
                                    {
                                        escritura.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                                    }
                                }
                            }
                        }
                        catch
                        {
                            // Ignore inaccessible or transient subkeys.
                        }
                    }
                }
            }
            catch
            {
                // Ignore registry failures silently so tray operation is never disrupted.
            }
        }

        void ActualizarChecksMenu()
        {
            if (itemsModo == null) return;
            string modoActual = estadoActual != null && !string.IsNullOrEmpty(estadoActual.Modo)
                ? estadoActual.Modo
                : vista.UltimoModo;

            for (int i = 0; i < itemsModo.Length; i++)
            {
                ToolStripMenuItem item = itemsModo[i];
                if (item != null)
                {
                    item.Checked = string.Equals((string)item.Tag, modoActual, StringComparison.Ordinal);
                }
            }
        }

        string FormatearTextoBandeja(Estado estado)
        {
            if (estado == null)
            {
                return "Xeon Control\nSin motor";
            }

            Modo modo = Modo.Buscar(estado.Modo) ?? Modo.Buscar(vista.UltimoModo) ?? Modo.Automatico;
            float? cpu = estado.Cpu;
            if (estado.Nucleos != null && estado.Nucleos.Length > 0)
            {
                float max = estado.Nucleos[0];
                for (int i = 1; i < estado.Nucleos.Length; i++)
                {
                    if (estado.Nucleos[i] > max) max = estado.Nucleos[i];
                }
                cpu = max;
            }

            string textoCpu = cpu.HasValue
                ? Math.Round(cpu.Value, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + "°"
                : "--°";
            string textoGpu = estado.Gpu.HasValue
                ? Math.Round(estado.Gpu.Value, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + "°"
                : "--°";

            string texto = "Xeon Control\n" + modo.Nombre + " · CPU " + textoCpu + " · Gráfica " + textoGpu;
            return texto.Length <= 63 ? texto : texto.Substring(0, 63);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            long segundos = (long)(GetTickCount64() / 1000UL);
            Panel.Dibujar(e.Graphics, estadoActual, segundos, vista, escala);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            ZonaPanel zona = Panel.DetectarZona(new PointF(e.X, e.Y), vista.AjustesAbiertos, escala);
            Cursor = zona.EsClicable ? Cursors.Hand : Cursors.Default;

            if (!zona.Equals(vista.BajoRaton))
            {
                vista.BajoRaton = zona;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (vista.BajoRaton.Tipo != TipoZona.Ninguna)
            {
                vista.BajoRaton = ZonaPanel.Ninguna;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            ZonaPanel zona = Panel.DetectarZona(new PointF(e.X, e.Y), vista.AjustesAbiertos, escala);

            switch (zona.Tipo)
            {

                case TipoZona.BotonAjustes:
                case TipoZona.BotonVolver:
                    vista.AjustesAbiertos = !vista.AjustesAbiertos;
                    vista.BajoRaton = Panel.DetectarZona(new PointF(e.X, e.Y), vista.AjustesAbiertos, escala);
                    Cursor = vista.BajoRaton.EsClicable ? Cursors.Hand : Cursors.Default;
                    Invalidate();
                    break;

                case TipoZona.InterruptorAjuste:
                    if (zona.Indice == 2)
                    {
                        EncolarOrden(OrdenAlternarLuces);
                    }
                    else
                    {
                        vista.AlternarAjuste(zona.Indice);
                        GuardarPreferenciasVentana();
                        ActualizarBandeja();
                        Invalidate();
                    }
                    break;

                case TipoZona.InterruptorAutomatico:
                    EncolarOrden(() => "modo " + (vista.UltimoModo == Modo.Automatico.Clave
                        ? ultimoModoManual : Modo.Automatico.Clave));
                    break;

                case TipoZona.ModoManual:
                    EncolarOrden(() => "modo " + zona.Valor);
                    break;

                case TipoZona.OpcionGrafica:
                    EncolarOrden(() => "grafica " + zona.Valor);
                    break;
            }
        }

        string OrdenAlternarLuces()
        {
            if (estadoActual?.Luces != null) return estadoActual.Luces.Value ? "luces no" : "luces si";
            MostrarAviso(estadoActual == null ? "Sin motor" : "No se encuentra el controlador de luces");
            return null;
        }

        void GuardarPreferenciasVentana()
        {
            ajustesVentana.TrayCpu = vista.TemperaturaProcesador;
            ajustesVentana.TrayGpu = vista.TemperaturaGrafica;
            ajustesVentana.UltimoManual = ultimoModoManual;
            try
            {
                ajustesVentana.Guardar();
            }
            catch
            {
                // Ignore disk errors when persisting window preferences.
            }
        }

        sealed class ColoresMenu : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => ColorFondoMenu;
            public override Color ImageMarginGradientBegin => ColorFondoMenu;
            public override Color ImageMarginGradientMiddle => ColorFondoMenu;
            public override Color ImageMarginGradientEnd => ColorFondoMenu;
            public override Color MenuBorder => ColorSeparadorMenu;
            public override Color MenuItemBorder => ColorFilaResaltada;
            public override Color MenuItemSelected => ColorFilaResaltada;
            public override Color MenuItemSelectedGradientBegin => ColorFilaResaltada;
            public override Color MenuItemSelectedGradientEnd => ColorFilaResaltada;
            public override Color MenuItemPressedGradientBegin => ColorFilaResaltada;
            public override Color MenuItemPressedGradientMiddle => ColorFilaResaltada;
            public override Color MenuItemPressedGradientEnd => ColorFilaResaltada;
            public override Color CheckBackground => ColorFondoMenu;
            public override Color CheckSelectedBackground => ColorFilaResaltada;
            public override Color CheckPressedBackground => ColorFilaResaltada;
            public override Color SeparatorDark => ColorSeparadorMenu;
            public override Color SeparatorLight => ColorFondoMenu;
        }

        sealed class PintorMenu : ToolStripProfessionalRenderer
        {
            public PintorMenu() : base(new ColoresMenu())
            {
                RoundedEdges = false;
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = ColorTextoMenu;
                base.OnRenderItemText(e);
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                Rectangle r = e.ImageRectangle;
                if (r.Width <= 0 || r.Height <= 0) return;

                SmoothingMode anterior = e.Graphics.SmoothingMode;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var lapiz = new Pen(ColorTextoMenu, 1.8f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round,
                })
                {
                    float cx = r.Left + r.Width * 0.5f;
                    float cy = r.Top + r.Height * 0.5f;
                    PointF p1 = new PointF(cx - 4.5f, cy + 0.5f);
                    PointF p2 = new PointF(cx - 1.2f, cy + 3.8f);
                    PointF p3 = new PointF(cx + 4.8f, cy - 3.2f);
                    e.Graphics.DrawLines(lapiz, new[] { p1, p2, p3 });
                }
                e.Graphics.SmoothingMode = anterior;
            }
        }
    }
}
