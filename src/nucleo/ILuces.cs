namespace XeonControl.Nucleo
{
    // Hardware abstraction for the PC case lights controller so the lights logic can be tested without USB hardware.
    public interface ILuces
    {
        bool Aplicar(bool encendidas);
    }
}
