using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace XeonControl.Nucleo
{
    // Coordinates hardware readings, regulator ticks, fan writes, and pipe commands.
    public sealed class Motor
    {
        public const float TemperaturaSeguridadGrafica = 84f;
        static readonly TimeSpan PlazoSinSensor = TimeSpan.FromSeconds(30);
        const int IntentosAlSoltar = 3;

        readonly object candadoEstado = new object();
        readonly object candadoPaso = new object();
        readonly IEquipo equipo;
        readonly Ajustes ajustes;
        readonly Action<string> registrar;
        readonly bool soloLectura;
        readonly GestorLuces luces;
        readonly Regulador regulador = new Regulador();
        readonly Func<TimeSpan> reloj;
        readonly Dictionary<string, (float Temperatura, TimeSpan Instante)> nucleosRecientes =
            new Dictionary<string, (float, TimeSpan)>(StringComparer.Ordinal);
        readonly ControlVentilador ventiladores;
        readonly ControlVentilador grafica;

        TimeSpan? sinTemperaturaGraficaDesde;
        bool refuerzoGrafica;
        bool graficaCedidaPorTemperatura;
        bool lecturaPerdida;
        volatile bool paradaPedida;
        bool devolucionIniciada;
        Estado estado;

        public Motor(IEquipo equipo, Ajustes ajustes, Action<string> registrar)
            : this(equipo, ajustes, registrar, false, null)
        {
        }

        public Motor(IEquipo equipo, Ajustes ajustes, Action<string> registrar, bool soloLectura, GestorLuces luces = null)
            : this(equipo, ajustes, registrar, soloLectura, luces, null)
        {
        }

        public Motor(IEquipo equipo, Ajustes ajustes, Action<string> registrar, bool soloLectura, GestorLuces luces,
            Func<TimeSpan> reloj)
        {
            this.equipo = equipo ?? throw new ArgumentNullException(nameof(equipo));
            this.ajustes = ajustes ?? new Ajustes();
            this.registrar = registrar;
            this.soloLectura = soloLectura;
            this.luces = luces;
            var cronometro = Stopwatch.StartNew();
            this.reloj = reloj ?? (() => cronometro.Elapsed);
            ventiladores = new ControlVentilador(equipo.Ventiladores, "ventiladores");
            grafica = new ControlVentilador(equipo.Grafica, "grafica");

            estado = new Estado
            {
                Modo = (Modo.Buscar(this.ajustes.Modo) ?? Modo.Automatico).Clave,
                Grafica = Ajustes.GraficaValida(this.ajustes.Grafica) ? this.ajustes.Grafica : Ajustes.GraficaPredeterminada,
            };

            Registrar("Inicio en modo " + estado.Modo + " y grafica " + estado.Grafica);
        }

        public Estado EstadoActual
        {
            get
            {
                Estado copia;
                lock (candadoEstado) copia = estado.Copiar();
                copia.Luces = luces?.Encendidas;
                return copia;
            }
        }

        public void Paso()
        {
            lock (candadoPaso)
            {
                // After shutdown a late tick may only retry a failed release.
                if (paradaPedida)
                {
                    DevolverAlParar();
                    return;
                }

                Estado seleccion;
                lock (candadoEstado) seleccion = estado;
                var avisos = new List<string>();
                Lectura lectura;
                try
                {
                    lectura = equipo.Leer() ?? new Lectura();
                }
                catch (Exception ex)
                {
                    avisos.Add("Error al leer sensores: " + ex.Message);
                    lectura = new Lectura();
                }

                if (paradaPedida) return;
                bool seguridadAntes = regulador.Seguridad;
                TimeSpan ahora = reloj();
                float[] nucleos = ActualizarNucleos(lectura, ahora);
                float? temperaturaCpu = nucleos.Length > 0 ? nucleos.Max() : lectura.Cpu;
                float? pedido = regulador.Paso(Modo.Buscar(seleccion.Modo), temperaturaCpu);
                bool seguridadAhora = regulador.Seguridad;

                if (!seguridadAntes && seguridadAhora)
                {
                    avisos.Add("Seguridad activada a 100 %");
                }
                else if (seguridadAntes && !seguridadAhora)
                {
                    avisos.Add("Seguridad desactivada");
                }

                bool control = false;
                if (pedido.HasValue)
                {
                    control = ventiladores.Ajustar(pedido.Value, avisos);
                    if (lecturaPerdida)
                    {
                        lecturaPerdida = false;
                        avisos.Add("Lectura de temperatura recuperada");
                    }
                }
                else if (ventiladores.PendienteDevolver)
                {
                    if (!lecturaPerdida)
                    {
                        lecturaPerdida = true;
                        avisos.Add("Lectura perdida");
                    }
                    ventiladores.Devolver(avisos);
                }

                ActualizarGrafica(seleccion.Grafica, lectura.Gpu, ahora, avisos);

                var muestra = new Estado
                {
                    Control = !soloLectura && control,
                    Seguridad = seguridadAhora,
                    Cpu = temperaturaCpu,
                    Nucleos = nucleos,
                    Uso = lectura.Uso,
                    Pedido = pedido,
                    Ventilador = lectura.Ventilador,
                    Rpm = lectura.Rpm,
                    Gpu = lectura.Gpu,
                    GpuUso = lectura.GpuUso,
                    GpuVentilador = lectura.GpuVentilador,
                    GpuRpm = lectura.GpuRpm,
                };
                lock (candadoEstado)
                {
                    // A command received during I/O is already visible and applies to the next step.
                    muestra.Modo = estado.Modo;
                    muestra.Grafica = estado.Grafica;
                    estado = muestra;
                }
                foreach (string aviso in avisos) Registrar(aviso);
            }
        }

        float[] ActualizarNucleos(Lectura lectura, TimeSpan ahora)
        {
            var caducados = nucleosRecientes.Where(n => ahora - n.Value.Instante > PlazoSinSensor)
                .Select(n => n.Key).ToArray();
            foreach (string nombre in caducados) nucleosRecientes.Remove(nombre);

            bool hayLectura = false;
            if (lectura.Nucleos != null)
            {
                var validosPorNombre = lectura.Nucleos.Where(n => Regulador.TemperaturaValida(n.Temperatura))
                    .GroupBy(n => n.Nombre, StringComparer.Ordinal);
                foreach (var sensor in validosPorNombre)
                {
                    nucleosRecientes[sensor.Key] = (sensor.Max(n => n.Temperatura), ahora);
                    hayLectura = true;
                }
            }
            if (!hayLectura) return Array.Empty<float>();
            // The panel numbers cores by position. For "CPU Core #N", length then ordinal name gives numeric order.
            return nucleosRecientes.OrderBy(n => n.Key.Length).ThenBy(n => n.Key, StringComparer.Ordinal)
                .Select(n => n.Value.Temperatura).ToArray();
        }

        void ActualizarGrafica(string graficaActual, float? temperatura, TimeSpan ahora, List<string> avisos)
        {
            bool valida = Regulador.TemperaturaValida(temperatura);
            if (valida)
            {
                refuerzoGrafica = temperatura.Value >= TemperaturaSeguridadGrafica;
                sinTemperaturaGraficaDesde = null;
            }
            else if (!sinTemperaturaGraficaDesde.HasValue)
            {
                sinTemperaturaGraficaDesde = ahora;
            }

            bool fija = graficaActual != Ajustes.GraficaPredeterminada;
            bool ceder = fija && ahora - sinTemperaturaGraficaDesde > PlazoSinSensor;
            if (ceder && !graficaCedidaPorTemperatura)
                avisos.Add("Lectura de grafica perdida: se solicita el control automatico");
            else if (graficaCedidaPorTemperatura && fija && valida)
                avisos.Add("Lectura de grafica recuperada: se reanuda el ajuste fijo");
            graficaCedidaPorTemperatura = ceder;

            if (fija && !ceder)
                grafica.Ajustar(refuerzoGrafica ? 100f : float.Parse(graficaActual, CultureInfo.InvariantCulture), avisos);
            else if (grafica.PendienteDevolver)
                grafica.Devolver(avisos);
        }

        public string Atender(string peticion)
        {
            string limpia = (peticion ?? "").Trim();
            if (limpia == "estado") return EstadoActual.ATexto();
            if (limpia == "luces" || limpia.StartsWith("luces ", StringComparison.Ordinal))
            {
                string opcion = limpia.Length > 5 ? limpia.Substring(5).Trim() : "";
                if (opcion != "si" && opcion != "no")
                {
                    return "error opcion de luces desconocida: " + opcion;
                }
                if (luces == null)
                {
                    return GestorLuces.ErrorNoEncontrado;
                }

                // Talking to the USB lights controller can block for up to a second and must never delay Paso().
                return luces.Pedir(opcion == "si");
            }

            lock (ajustes)
            {
                string mensaje;
                lock (candadoEstado)
                {
                    var nuevoEstado = estado.Copiar();
                    if (limpia.StartsWith("modo ", StringComparison.Ordinal))
                    {
                        string clave = limpia.Substring(5).Trim();
                        Modo nuevo = Modo.Buscar(clave);
                        if (nuevo == null) return "error modo desconocido: " + clave;

                        ajustes.Modo = nuevoEstado.Modo = nuevo.Clave;
                        mensaje = "Modo cambiado a " + nuevo.Clave;
                    }
                    else if (limpia.StartsWith("grafica ", StringComparison.Ordinal))
                    {
                        string opcion = limpia.Substring(8).Trim();
                        if (!Ajustes.GraficaValida(opcion)) return "error opcion de grafica desconocida: " + opcion;

                        ajustes.Grafica = nuevoEstado.Grafica = opcion;
                        mensaje = "Grafica cambiada a " + opcion;
                    }
                    else return "error peticion desconocida";
                    estado = nuevoEstado;
                }
                string respuesta = ajustes.GuardarCambio(Registrar);
                Registrar(mensaje);
                return respuesta;
            }
        }

        public void Soltar()
        {
            paradaPedida = true;
            if (!Monitor.TryEnter(candadoPaso, 2000))
            {
                Registrar("El paso no ha terminado en 2 s. No se devuelve el control al equipo.");
                return;
            }
            try
            {
                DevolverAlParar();
                // The host closes the hardware after this call. Retry transient failures here.
                for (int intento = 1; intento < IntentosAlSoltar && (ventiladores.PendienteDevolver || grafica.PendienteDevolver); intento++)
                {
                    Thread.Sleep(100);
                    DevolverAlParar();
                }
            }
            finally { Monitor.Exit(candadoPaso); }
        }

        void DevolverAlParar()
        {
            bool primeraVez = !devolucionIniciada;
            devolucionIniciada = true;
            var avisos = new List<string>();
            bool graficaFija;
            lock (candadoEstado) graficaFija = estado.Grafica != Ajustes.GraficaPredeterminada;
            if (primeraVez || ventiladores.PendienteDevolver)
            {
                ventiladores.Devolver(avisos);
                lock (candadoEstado)
                {
                    var nuevoEstado = estado.Copiar();
                    nuevoEstado.Control = false;
                    estado = nuevoEstado;
                }
            }
            if (grafica.PendienteDevolver || (primeraVez && graficaFija))
            {
                grafica.Devolver(avisos);
            }
            foreach (string aviso in avisos) Registrar(aviso);
        }

        void Registrar(string mensaje)
        {
            try
            {
                registrar?.Invoke(mensaje);
            }
            catch
            {
            }
        }
    }
}
