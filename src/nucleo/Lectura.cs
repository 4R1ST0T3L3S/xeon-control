namespace XeonControl.Nucleo
{
    // One snapshot of raw hardware sensor values.
    public sealed class Lectura
    {
        float? cpuSinNucleos;

        public float? Cpu
        {
            get
            {
                if (Nucleos == null) return Regulador.TemperaturaValida(cpuSinNucleos) ? cpuSinNucleos : null;

                float? maximo = null;
                foreach (var nucleo in Nucleos)
                {
                    float valor = nucleo.Temperatura;
                    if (Regulador.TemperaturaValida(valor) && (!maximo.HasValue || valor > maximo.Value))
                    {
                        maximo = valor;
                    }
                }
                return maximo;
            }
            set { cpuSinNucleos = value; }
        }

        // A scalar-only source leaves this null. An empty scan has no valid CPU reading.
        public (string Nombre, float Temperatura)[] Nucleos { get; set; }
        public float? Uso { get; set; }
        public float? Ventilador { get; set; }
        public float? Rpm { get; set; }
        public float? Gpu { get; set; }
        public float? GpuUso { get; set; }
        public float? GpuVentilador { get; set; }
        public float? GpuRpm { get; set; }
    }
}
