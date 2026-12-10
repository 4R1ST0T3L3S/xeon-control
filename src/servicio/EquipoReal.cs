using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using LibreHardwareMonitor.Hardware;
using XeonControl.Nucleo;

namespace XeonControl.Servicio
{
    // Hardware adapter using LibreHardwareMonitor and PawnIO.
    public sealed class EquipoReal : IEquipo, IDisposable
    {
        // Sensor identifiers for the owner's PC; a first-run assistant will detect them later.
        public const string IdControlVentiladores = "/lpc/nct6779d/0/control/1";
        public const string IdGiroVentiladores = "/lpc/nct6779d/0/fan/1";
        public const string IdUsoCpu = "/intelcpu/0/load/0";
        public const string IdTemperaturaGrafica = "/gpu-nvidia/0/temperature/0";
        public const string IdUsoGrafica = "/gpu-nvidia/0/load/0";
        public const string IdGiroGrafica = "/gpu-nvidia/0/fan/1";
        public const string IdControlGrafica = "/gpu-nvidia/0/control/0";

        static readonly TimeSpan IntervaloReintentoChip = TimeSpan.FromSeconds(30);

        readonly Computer pc;
        readonly bool soloLectura;
        readonly Stopwatch reloj = Stopwatch.StartNew();
        readonly Reintento reintentoChip = new Reintento(IntervaloReintentoChip);
        bool chipPerdido;
        bool errorBusquedaChip;
        bool cerrado;

        public EquipoReal(bool soloLectura)
        {
            this.soloLectura = soloLectura;
            pc = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMotherboardEnabled = true,
            };
            pc.Open();

            // Processor temperatures require two updates about 1.2 s apart before readings are valid.
            Actualizar();
            Thread.Sleep(1200);
            Actualizar();
        }

        public Lectura Leer()
        {
            Actualizar();
            VigilarChipVentiladores();

            var nucleos = new List<(string Nombre, float Temperatura)>(18);

            foreach (IHardware h in pc.Hardware)
            {
                if (h.HardwareType != HardwareType.Cpu) continue;
                RecogerNucleos(h, nucleos);
            }

            return new Lectura
            {
                Nucleos = nucleos.ToArray(),
                Uso = Valor(IdUsoCpu),
                Ventilador = Valor(IdControlVentiladores),
                Rpm = Valor(IdGiroVentiladores),
                Gpu = Valor(IdTemperaturaGrafica),
                GpuUso = Valor(IdUsoGrafica),
                GpuVentilador = Valor(IdControlGrafica),
                GpuRpm = Valor(IdGiroGrafica),
            };
        }

        void VigilarChipVentiladores()
        {
            if (Buscar(IdControlVentiladores) != null)
            {
                if (chipPerdido)
                {
                    Registro.Escribir("Chip de ventiladores encontrado de nuevo");
                    chipPerdido = false;
                }
                errorBusquedaChip = false;
                return;
            }

            if (!chipPerdido)
            {
                Registro.Escribir("Chip de ventiladores no encontrado: se buscara de nuevo cada 30 s");
                chipPerdido = true;
            }

            if (!reintentoChip.Toca(reloj.Elapsed)) return;

            try
            {
                // Re-enumerating only the motherboard avoids the 1.2 s CPU warmup and GPU probing.
                pc.IsMotherboardEnabled = false;
                pc.IsMotherboardEnabled = true;
                Actualizar();
                errorBusquedaChip = false;
                if (Buscar(IdControlVentiladores) != null)
                {
                    Registro.Escribir("Chip de ventiladores encontrado de nuevo");
                    chipPerdido = false;
                }
            }
            catch (Exception ex)
            {
                if (!errorBusquedaChip)
                {
                    Registro.Escribir("Error al buscar el chip de ventiladores: " + ex.Message);
                    errorBusquedaChip = true;
                }
            }
        }

        public void Ventiladores(float? porcentaje)
        {
            if (soloLectura) return;
            AplicarControl(IdControlVentiladores, porcentaje);
        }

        public void Grafica(float? porcentaje)
        {
            if (soloLectura) return;
            AplicarControl(IdControlGrafica, porcentaje);
        }

        void AplicarControl(string id, float? porcentaje)
        {
            ISensor sensor = Buscar(id);
            var control = sensor?.Control;
            if (control == null) throw new InvalidOperationException("Control no disponible: " + id);

            if (porcentaje.HasValue)
            {
                control.SetSoftware(porcentaje.Value);
            }
            else
            {
                control.SetDefault();
            }
        }

        static void RecogerNucleos(IHardware h, List<(string Nombre, float Temperatura)> nucleos)
        {
            foreach (ISensor s in h.Sensors)
            {
                if (s.SensorType != SensorType.Temperature) continue;
                if (!s.Name.StartsWith("CPU Core #", StringComparison.Ordinal)) continue;
                if (s.Name.IndexOf("Distance", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                float? valor = s.Value;
                if (Regulador.TemperaturaValida(valor)) nucleos.Add((s.Name, valor.Value));
            }

            foreach (IHardware sub in h.SubHardware)
            {
                RecogerNucleos(sub, nucleos);
            }
        }

        void Actualizar()
        {
            foreach (IHardware h in pc.Hardware)
            {
                Actualizar(h);
            }
        }

        static void Actualizar(IHardware h)
        {
            h.Update();
            foreach (IHardware sub in h.SubHardware)
            {
                Actualizar(sub);
            }
        }

        float? Valor(string id)
        {
            ISensor s = Buscar(id);
            if (s == null || !s.Value.HasValue || float.IsNaN(s.Value.Value)) return null;
            return s.Value.Value;
        }

        ISensor Buscar(string id)
        {
            foreach (IHardware h in pc.Hardware)
            {
                ISensor s = Buscar(h, id);
                if (s != null) return s;
            }
            return null;
        }

        static ISensor Buscar(IHardware h, string id)
        {
            foreach (ISensor s in h.Sensors)
            {
                if (s.Identifier.ToString() == id) return s;
            }
            foreach (IHardware sub in h.SubHardware)
            {
                ISensor s = Buscar(sub, id);
                if (s != null) return s;
            }
            return null;
        }

        public void Dispose()
        {
            if (cerrado) return;
            cerrado = true;
            try
            {
                pc.Close();
            }
            catch
            {
            }
            Registro.Vaciar();
        }
    }
}
