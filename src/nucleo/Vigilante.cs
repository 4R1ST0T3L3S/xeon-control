using System.Threading;

namespace XeonControl.Nucleo
{
    public sealed class Vigilante
    {
        int ticsSinPaso;

        public void PasoCompletado() => Interlocked.Exchange(ref ticsSinPaso, 0);

        public bool Tic() => Interlocked.Increment(ref ticsSinPaso) == 10;
    }
}
