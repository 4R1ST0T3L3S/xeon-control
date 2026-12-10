using System;
using System.Collections.Generic;

namespace XeonControl.Nucleo
{
    // A failed write can leave the hardware in manual mode even though control is unconfirmed.
    sealed class ControlVentilador
    {
        readonly Action<float?> aplicar;
        readonly string nombre;
        bool falloAjuste;
        bool falloDevolucion;

        public ControlVentilador(Action<float?> aplicar, string nombre)
        {
            this.aplicar = aplicar;
            this.nombre = nombre;
        }

        public bool PendienteDevolver { get; private set; }

        public bool Ajustar(float porcentaje, List<string> avisos)
        {
            PendienteDevolver = true;
            return Escribir(porcentaje, ref falloAjuste, avisos);
        }

        public void Devolver(List<string> avisos)
        {
            PendienteDevolver = !Escribir(null, ref falloDevolucion, avisos);
        }

        bool Escribir(float? porcentaje, ref bool fallo, List<string> avisos)
        {
            try
            {
                aplicar(porcentaje);
            }
            catch (Exception ex)
            {
                if (!fallo)
                {
                    string accion = porcentaje.HasValue ? "ajustar " : "devolver ";
                    avisos.Add("Error al " + accion + nombre + ": " + ex.Message);
                }
                fallo = true;
                return false;
            }

            if (fallo)
            {
                avisos.Add(porcentaje.HasValue ? "Ajuste de " + nombre + " recuperado" : "Devolucion de " + nombre + " recuperada");
                fallo = false;
            }
            return true;
        }
    }
}
