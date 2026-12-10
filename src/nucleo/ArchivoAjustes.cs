using System.IO;
using System.Text;

namespace XeonControl.Nucleo
{
    internal static class ArchivoAjustes
    {
        internal static void Guardar(string destino, string contenido)
        {
            destino = Path.GetFullPath(destino);
            string carpeta = Path.GetDirectoryName(destino);
            Directory.CreateDirectory(carpeta);
            string temporal = Path.Combine(carpeta, Path.GetRandomFileName());
            byte[] datos = Encoding.UTF8.GetBytes(contenido);
            var archivo = new FileStream(temporal, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (archivo)
                {
                    archivo.Write(datos, 0, datos.Length);
                    archivo.Flush(true);
                }

                if (!File.Exists(destino))
                {
                    try
                    {
                        File.Move(temporal, destino);
                        return;
                    }
                    catch (IOException) when (File.Exists(destino))
                    {
                        // Another writer published the first version before this move.
                    }
                }
                File.Replace(temporal, destino, null);
            }
            catch
            {
                File.Delete(temporal);
                throw;
            }
        }
    }
}
