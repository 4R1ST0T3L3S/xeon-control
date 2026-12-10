using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using XeonControl.Nucleo;

namespace XeonControl.Servicio
{
    // Appends timestamped log lines to ProgramData\XeonControl\registro.txt with 1 MB rotation.
    public static class Registro
    {
        public const long MaximoBytes = 1024 * 1024;

        const int MaximoLineas = 256;
        const int EsperaVaciadoMs = 500;
        static readonly ColaRegistro Cola = new ColaRegistro(MaximoLineas, EscribirEnDisco);

        static Registro()
        {
            AppDomain.CurrentDomain.ProcessExit += (s, e) => Vaciar();
        }

        public static void Escribir(string texto)
        {
            Cola.Encolar(texto);
        }

        internal static void Vaciar()
        {
            Cola.Vaciar(EsperaVaciadoMs);
        }

        static void EscribirEnDisco(string linea)
        {
            string carpeta = Ajustes.CarpetaPredeterminada;
            Directory.CreateDirectory(carpeta);
            string ruta = Path.Combine(carpeta, "registro.txt");

            var info = new FileInfo(ruta);
            if (info.Exists && info.Length > MaximoBytes)
            {
                string anterior = Path.Combine(carpeta, "registro.anterior.txt");
                if (File.Exists(anterior)) File.Delete(anterior);
                File.Move(ruta, anterior);
            }

            File.AppendAllText(ruta, linea + Environment.NewLine, new UTF8Encoding(false));
        }
    }

    sealed class ColaRegistro
    {
        readonly Queue<string> pendientes = new Queue<string>();
        readonly int capacidad;
        readonly Action<string> escribir;
        Thread hilo;
        long descartadas;

        public ColaRegistro(int capacidad, Action<string> escribir)
        {
            if (capacidad < 1) throw new ArgumentOutOfRangeException(nameof(capacidad));
            this.capacidad = capacidad;
            this.escribir = escribir;
        }

        public void Encolar(string texto)
        {
            lock (pendientes)
            {
                if (pendientes.Count == capacidad)
                {
                    pendientes.Dequeue();
                    descartadas++;
                }
                pendientes.Enqueue(ConFecha(texto));
                if (hilo != null) return;
                hilo = new Thread(EscribirPendientes) { IsBackground = true, Name = "XeonControl_Registro" };
                hilo.Start();
            }
        }

        public bool Vaciar(int esperaMs)
        {
            Thread escritor;
            lock (pendientes) escritor = hilo;
            return escritor == null || escritor.Join(esperaMs);
        }

        void EscribirPendientes()
        {
            while (true)
            {
                string linea;
                long perdidas;
                lock (pendientes)
                {
                    if (pendientes.Count == 0)
                    {
                        hilo = null;
                        return;
                    }
                    linea = pendientes.Dequeue();
                    perdidas = descartadas;
                    descartadas = 0;
                }

                if (perdidas > 0) IntentarEscribir(ConFecha("Lineas de registro descartadas: " + perdidas));
                IntentarEscribir(linea);
            }
        }

        static string ConFecha(string texto)
        {
            return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " " + texto;
        }

        void IntentarEscribir(string linea)
        {
            try
            {
                escribir(linea);
            }
            catch
            {
                // A failure to write the log must never stop the engine.
            }
        }
    }
}
