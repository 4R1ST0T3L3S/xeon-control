using System;

namespace XeonControl.Nucleo
{
    // Rate-limits repeated actions so at least a fixed interval elapses between executions.
    public sealed class Reintento
    {
        readonly TimeSpan intervalo;
        TimeSpan? ultimo;

        public Reintento(TimeSpan intervalo)
        {
            if (intervalo < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(intervalo));
            this.intervalo = intervalo;
        }

        public bool Toca(TimeSpan ahora)
        {
            if (ultimo.HasValue && ahora - ultimo.Value < intervalo) return false;
            ultimo = ahora;
            return true;
        }
    }
}
