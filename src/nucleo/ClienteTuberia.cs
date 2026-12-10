using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace XeonControl.Nucleo
{
    public enum ResultadoOrden { Aceptada, AceptadaConAviso, Error }

    // Named pipe client that sends one UTF-8 line request and reads one line response.
    public static class ClienteTuberia
    {
        public const string NombreTuberia = ServidorTuberia.NombreTuberia;
        const int MaximoRespuestaBytes = 4096;

        public static ResultadoOrden ClasificarOrden(string respuesta)
        {
            if (respuesta == "ok") return ResultadoOrden.Aceptada;
            if (respuesta != null && respuesta.StartsWith("aviso", StringComparison.Ordinal))
                return ResultadoOrden.AceptadaConAviso;
            return ResultadoOrden.Error;
        }

        public static string Pedir(string nombre, string peticion, int esperaMs = 2000)
        {
            if (string.IsNullOrWhiteSpace(nombre)) throw new ArgumentNullException(nameof(nombre));
            if (esperaMs < Timeout.Infinite) throw new ArgumentOutOfRangeException(nameof(esperaMs));
            var reloj = Stopwatch.StartNew();

            // Generic write also requests CreateNewInstance, which belongs to the server.
            using (var cliente = new NamedPipeClientStream(".", nombre, PipeAccessRights.ReadWrite,
                PipeOptions.Asynchronous, TokenImpersonationLevel.Identification, HandleInheritability.None))
            {
                cliente.Connect(Restante(reloj, esperaMs));
                byte[] salida = Encoding.UTF8.GetBytes(peticion + "\r\n");
                int restante = Restante(reloj, esperaMs);
                if (!cliente.WriteAsync(salida, 0, salida.Length).Wait(restante))
                    throw new TimeoutException("Tiempo de espera agotado al enviar la peticion.");

                return LeerRespuesta(cliente, reloj, esperaMs);
            }
        }

        internal static string LeerRespuesta(Stream origen, Stopwatch reloj, int esperaMs)
        {
            // Allow up to 4096 payload bytes plus CRLF, even across separate reads.
            var datos = new byte[MaximoRespuestaBytes + 2];
            int total = 0;
            while (total < datos.Length)
            {
                int restante = Restante(reloj, esperaMs);
                Task<int> lectura = origen.ReadAsync(datos, total, datos.Length - total);
                if (!lectura.Wait(restante))
                    throw new TimeoutException("Tiempo de espera agotado al leer la respuesta.");
                int leidos = lectura.Result;
                int fin = Array.IndexOf(datos, (byte)'\n', total, leidos);
                if (fin >= 0 || leidos == 0)
                {
                    if (fin < 0) fin = total;
                    if (fin > 0 && datos[fin - 1] == '\r') fin--;
                    if (fin > MaximoRespuestaBytes) break;
                    return Encoding.UTF8.GetString(datos, 0, fin);
                }
                total += leidos;
                if (total > MaximoRespuestaBytes && datos[MaximoRespuestaBytes] != '\r') break;
            }
            throw new InvalidDataException("Respuesta de la tuberia demasiado larga.");
        }

        static int Restante(Stopwatch reloj, int esperaMs)
        {
            if (esperaMs == Timeout.Infinite) return Timeout.Infinite;
            long restante = esperaMs - reloj.ElapsedMilliseconds;
            if (restante < 0) throw new TimeoutException("Tiempo de espera agotado en la tuberia.");
            return (int)restante;
        }
    }
}
