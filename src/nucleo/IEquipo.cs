namespace XeonControl.Nucleo
{
    // Hardware abstraction for reading temperatures and setting fan controls.
    public interface IEquipo
    {
        Lectura Leer();
        void Ventiladores(float? porcentaje);
        void Grafica(float? porcentaje);
    }
}
