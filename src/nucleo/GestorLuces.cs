using System;
using System.Threading;

namespace XeonControl.Nucleo
{
    // Coordinates PC case lights requests, periodic retries, wake re-application, and persistence.
    public sealed class GestorLuces
    {
        public const string ErrorNoEncontrado = "error no se encuentra el controlador de luces";
        static readonly TimeSpan IntervaloReintento = TimeSpan.FromSeconds(30);

        readonly object candado = new object();
        readonly ILuces luces;
        readonly Ajustes ajustes;
        readonly Action<string> registrar;

        bool pendiente = true;
        bool falloRegistrado;
        DateTime? ultimoIntentoUtc;
        int estadoActual = -1;

        public GestorLuces(ILuces luces, Ajustes ajustes, Action<string> registrar)
        {
            this.luces = luces ?? throw new ArgumentNullException(nameof(luces));
            this.ajustes = ajustes ?? new Ajustes();
            this.registrar = registrar;
        }

        public bool? Encendidas
        {
            get
            {
                int valor = Interlocked.CompareExchange(ref estadoActual, 0, 0);
                return valor < 0 ? (bool?)null : valor == 1;
            }
        }

        public string Pedir(bool encendidas)
        {
            lock (candado)
            {
                if (!AplicarSeguro(encendidas))
                {
                    pendiente = true;
                    Interlocked.Exchange(ref estadoActual, -1);
                    RegistrarFalloUnaVez();
                    return ErrorNoEncontrado;
                }

                pendiente = false;
                falloRegistrado = false;
                Interlocked.Exchange(ref estadoActual, encendidas ? 1 : 0);
                string respuesta;
                lock (ajustes)
                {
                    ajustes.Luces = encendidas;
                    respuesta = ajustes.GuardarCambio(Registrar);
                }
                Registrar("Luces " + (encendidas ? "encendidas" : "apagadas"));
                return respuesta;
            }
        }

        public void Mantener(DateTime ahoraUtc)
        {
            lock (candado)
            {
                if (!pendiente) return;
                // A backward clock jump starts a new retry interval at the new time.
                if (ahoraUtc >= ultimoIntentoUtc && ahoraUtc - ultimoIntentoUtc < IntervaloReintento) return;

                ultimoIntentoUtc = ahoraUtc;
                bool objetivo = ajustes.Luces;
                if (AplicarSeguro(objetivo))
                {
                    pendiente = false;
                    falloRegistrado = false;
                    Interlocked.Exchange(ref estadoActual, objetivo ? 1 : 0);
                    Registrar("Luces " + (objetivo ? "encendidas" : "apagadas"));
                }
                else
                {
                    pendiente = true;
                    Interlocked.Exchange(ref estadoActual, -1);
                    RegistrarFalloUnaVez();
                }
            }
        }

        public void Reaplicar()
        {
            lock (candado)
            {
                pendiente = true;
                ultimoIntentoUtc = null;
            }
        }

        bool AplicarSeguro(bool encendidas)
        {
            try
            {
                return luces.Aplicar(encendidas);
            }
            catch
            {
                return false;
            }
        }

        void RegistrarFalloUnaVez()
        {
            if (falloRegistrado) return;
            falloRegistrado = true;
            Registrar("No se encuentra el controlador de luces");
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
