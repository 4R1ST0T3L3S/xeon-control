using System;
using System.ServiceProcess;
using System.Threading;

namespace XeonControl.Servicio
{
    // Windows Service wrapper that runs the Xeon Control engine loop on a background thread.
    public sealed class Servicio : ServiceBase
    {
        readonly ManualResetEventSlim parada = new ManualResetEventSlim(false);
        Thread hilo;

        public Servicio()
        {
            ServiceName = "XeonControl";
            CanShutdown = true;
            CanHandlePowerEvent = true;
        }

        protected override bool OnPowerEvent(PowerBroadcastStatus powerStatus)
        {
            if (powerStatus == PowerBroadcastStatus.ResumeSuspend ||
                powerStatus == PowerBroadcastStatus.ResumeAutomatic)
            {
                Programa.ReaplicarLuces();
            }
            return base.OnPowerEvent(powerStatus);
        }

        protected override void OnStart(string[] args)
        {
            parada.Reset();
            using (var inicio = new ManualResetEventSlim(false))
            {
                int codigoFallo = 0;
                string motivoFallo = null;

                hilo = new Thread(() =>
                {
                    int salida = Programa.EjecutarBucle(
                        soloLectura: false,
                        segundos: null,
                        imprimirConsola: false,
                        parada: parada,
                        alIniciar: (codigo, motivo) =>
                        {
                            codigoFallo = codigo;
                            motivoFallo = motivo;
                            inicio.Set();
                        });

                    // The loop only ends by itself when it failed. Ending the process lets
                    // Windows restart the service, instead of leaving it listed as running
                    // with nobody at the fans.
                    if (salida != 0 && codigoFallo == 0 && !parada.IsSet)
                    {
                        Registro.Escribir("El motor ha terminado por un error. Se cierra el proceso para que Windows reinicie el servicio. Codigo " + salida);
                        Registro.Vaciar();
                        Environment.Exit(salida);
                    }
                })
                {
                    IsBackground = true,
                    Name = "XeonControl_Motor",
                };

                hilo.Start();
                inicio.Wait();

                if (codigoFallo != 0)
                {
                    hilo.Join();
                    ExitCode = codigoFallo;
                    Registro.Escribir("Fallo al iniciar el servicio: " + motivoFallo);
                    Registro.Vaciar();
                    throw new InvalidOperationException(motivoFallo);
                }
            }
        }

        protected override void OnStop()
        {
            Detener();
        }

        protected override void OnShutdown()
        {
            Detener();
        }

        void Detener()
        {
            lock (parada) parada.Set();
            Thread t = hilo;
            if (t != null && !t.Join(5000))
            {
                Registro.Escribir("El motor no ha terminado en 5 s; el proceso se cierra sin devolver el control");
                Registro.Vaciar();
            }
        }
    }
}
