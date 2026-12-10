using System;
using HidSharp;
using XeonControl.Nucleo;

namespace XeonControl.Servicio
{
    // Drives the Corsair Lighting Node Pro (0x1B1C:0x0C0B) over USB HID to set both channels to fixed red or off.
    public sealed class LucesCorsair : ILuces
    {
        const int IdFabricante = 0x1B1C;
        const int IdProducto = 0x0C0B;
        const int LongitudSalida = 65;
        const int LongitudEntrada = 17;
        const int TiempoEsperaMs = 1000;

        public bool Aplicar(bool encendidas)
        {
            try
            {
                HidDevice dispositivo = DeviceList.Local.GetHidDeviceOrNull(vendorID: IdFabricante, productID: IdProducto);
                if (dispositivo == null || !dispositivo.TryOpen(out HidStream flujo))
                {
                    return false;
                }

                using (flujo)
                {
                    flujo.ReadTimeout = TiempoEsperaMs;
                    flujo.WriteTimeout = TiempoEsperaMs;

                    for (byte canal = 0; canal <= 1; canal++)
                    {
                        if (!Enviar(flujo, 0x37, canal)) return false;
                        if (!Enviar(flujo, 0x34, canal)) return false;
                        if (!Enviar(flujo, 0x38, canal, 0x01)) return false;
                    }

                    byte rojo = encendidas ? (byte)0xFF : (byte)0x00;
                    for (byte canal = 0; canal <= 1; canal++)
                    {
                        if (!Enviar(flujo, 0x35, canal, 0x00, 0xCC, 0x04, 0x01, 0x01, 0x00, 0xFF, rojo, 0x00, 0x00))
                        {
                            return false;
                        }
                    }

                    return Enviar(flujo, 0x33, 0xFF);
                }
            }
            catch
            {
                return false;
            }
        }

        static bool Enviar(HidStream flujo, byte comando, params byte[] datos)
        {
            var salida = new byte[LongitudSalida];
            salida[0] = 0x00;
            salida[1] = comando;
            if (datos != null && datos.Length > 0)
            {
                Array.Copy(datos, 0, salida, 2, datos.Length);
            }

            flujo.Write(salida, 0, salida.Length);

            var entrada = new byte[LongitudEntrada];
            int leidos = flujo.Read(entrada, 0, entrada.Length);
            return leidos >= 2 && entrada[1] == 0x00;
        }
    }
}
