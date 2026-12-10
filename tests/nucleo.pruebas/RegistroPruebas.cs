using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using XeonControl.Servicio;
using Xunit;

namespace XeonControl.Nucleo.Pruebas
{
    public class RegistroPruebas
    {
        [Fact]
        public void ColaLlenaDescartaLasMasAntiguasCuentaPerdidasYAcotaElVaciado()
        {
            using (var escribiendo = new ManualResetEventSlim())
            using (var continuar = new ManualResetEventSlim())
            {
                var lineas = new List<string>();
                var cola = new ColaRegistro(2, linea =>
                {
                    escribiendo.Set();
                    continuar.Wait(10000);
                    lineas.Add(linea);
                });

                try
                {
                    cola.Encolar("primera");
                    Assert.True(escribiendo.Wait(5000));
                    var productor = Task.Run(() =>
                    {
                        cola.Encolar("segunda");
                        cola.Encolar("tercera");
                        cola.Encolar("cuarta");
                        cola.Encolar("quinta");
                    });
                    Assert.True(productor.Wait(5000));
                    Assert.False(cola.Vaciar(10));
                }
                finally
                {
                    continuar.Set();
                    Assert.True(cola.Vaciar(5000));
                }

                Assert.Collection(lineas,
                    l => Assert.EndsWith(" primera", l),
                    l => Assert.EndsWith(" Lineas de registro descartadas: 2", l),
                    l => Assert.EndsWith(" cuarta", l),
                    l => Assert.EndsWith(" quinta", l));
            }
        }
    }
}
