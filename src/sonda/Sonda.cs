// Probe for Xeon Control: what LibreHardwareMonitor can see and move on this PC
// through the PawnIO driver, without FanControl.
//
//   Sonda.exe                         lists every temperature, fan and fan control.
//                                     Changes nothing; safe while FanControl is working.
//   Sonda.exe probar <control> <%>... sets that control to each percentage for 8 s,
//                                     prints what the fans did, then hands the control
//                                     back to the board or the card. Stop FanControl's
//                                     service first, or the two will fight.
//   Sonda.exe curva <folder> [service] thermal step test, see Curva.cs.
//   Sonda.exe carga <threads> <seconds> load only, see Curva.cs.
//
// Needs administrator rights (PawnIO refuses other users).
using System;
using System.Globalization;
using System.Threading;
using LibreHardwareMonitor.Hardware;

namespace XeonControl.Sonda
{
    static class Programa
    {
        static int Main(string[] args)
        {
            bool escribe = (args.Length >= 3 && args[0] == "probar") || (args.Length >= 2 && args[0] == "curva");
            if (!escribe) return Ejecutar(args);
            if (args[0] == "probar") return EjecutarConMutex(args, false);

            bool conServicio = args.Length > 2;
            int salida;
            try
            {
                Curva.Preparar(conServicio ? args[2] : null);
                salida = EjecutarConMutex(args, conServicio);
            }
            finally { Curva.ReanudarServicio(); }
            if (salida == 0) Thread.Sleep(15000);
            return salida;
        }

        static int EjecutarConMutex(string[] args, bool esperar)
        {
            Mutex escritor;
            try { escritor = new Mutex(false, @"Global\XeonControl.Escritor"); }
            catch (UnauthorizedAccessException)
            {
                Console.WriteLine("Acceso denegado al mutex de escritor de Xeon Control. No se abrira el equipo.");
                return 2;
            }
            using (escritor)
            {
                try
                {
                    // Wake on console close as well, so the stopped service can be restarted.
                    bool adquirido;
                    if (esperar)
                    {
                        int indice = WaitHandle.WaitAny(new WaitHandle[] { Curva.Cancelacion.WaitHandle, escritor }, 10000);
                        if (indice == 0) return 1;
                        adquirido = indice == 1;
                    }
                    else adquirido = escritor.WaitOne(0);
                    if (!adquirido)
                    {
                        Console.WriteLine("Otra instancia de Xeon Control tiene el control de los ventiladores.");
                        return 2;
                    }
                }
                catch (AbandonedMutexException) { /* The calling thread now owns the mutex. */ }
                try { return Ejecutar(args); }
                finally { escritor.ReleaseMutex(); }
            }
        }

        static int Ejecutar(string[] args)
        {
            var pc = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMotherboardEnabled = true,
            };
            try
            {
                pc.Open();
                // CPU temperatures need two readings a moment apart.
                Actualizar(pc);
                Thread.Sleep(1200);
                Actualizar(pc);

                if (args.Length >= 3 && args[0] == "probar") return Probar(pc, args);
                if (args.Length >= 3 && args[0] == "carga") return Curva.Carga(pc, int.Parse(args[1]), int.Parse(args[2]));
                if (args.Length >= 2 && args[0] == "curva") return Curva.Ejecutar(pc, args[1]);
                foreach (var h in pc.Hardware) Volcar(h, 0);
                return 0;
            }
            finally
            {
                pc.Close();
            }
        }

        internal static void Actualizar(Computer pc)
        {
            foreach (var h in pc.Hardware) Actualizar(h);
        }

        static void Actualizar(IHardware h)
        {
            h.Update();
            foreach (var sub in h.SubHardware) Actualizar(sub);
        }

        static void Volcar(IHardware h, int sangria)
        {
            string margen = new string(' ', sangria);
            Console.WriteLine("{0}[{1}] {2}  {3}", margen, h.HardwareType, h.Name, h.Identifier);
            foreach (var s in h.Sensors)
            {
                if (s.SensorType != SensorType.Temperature && s.SensorType != SensorType.Fan && s.SensorType != SensorType.Control) continue;
                string control = s.Control == null ? "" :
                    string.Format("  [modo {0}, de {1} a {2}]", s.Control.ControlMode, s.Control.MinSoftwareValue, s.Control.MaxSoftwareValue);
                Console.WriteLine("{0}  {1,-11} {2,-28} {3,-34} = {4:0.#}{5}", margen, s.SensorType, s.Name, s.Identifier, s.Value, control);
            }
            foreach (var sub in h.SubHardware) Volcar(sub, sangria + 2);
        }

        internal static ISensor Buscar(Computer pc, string id)
        {
            foreach (var h in pc.Hardware)
            {
                var s = Buscar(h, id);
                if (s != null) return s;
            }
            return null;
        }

        static ISensor Buscar(IHardware h, string id)
        {
            foreach (var s in h.Sensors)
                if (s.Identifier.ToString() == id) return s;
            foreach (var sub in h.SubHardware)
            {
                var s = Buscar(sub, id);
                if (s != null) return s;
            }
            return null;
        }

        static int Probar(Computer pc, string[] args)
        {
            ISensor control = Buscar(pc, args[1]);
            if (control == null || control.Control == null)
            {
                Console.WriteLine("No existe el control " + args[1]);
                return 1;
            }

            try
            {
                for (int i = 2; i < args.Length; i++)
                {
                    float pedido = float.Parse(args[i], CultureInfo.InvariantCulture);
                    control.Control.SetSoftware(pedido);
                    Thread.Sleep(8000);
                    Actualizar(pc);
                    Console.Write("pedido {0} %  leido {1:0.#} %  ", pedido, control.Value);
                    Giros(control.Hardware);
                }
            }
            finally
            {
                control.Control.SetDefault();
            }

            Thread.Sleep(8000);
            Actualizar(pc);
            Console.Write("devuelto     leido {0:0.#} %  ", control.Value);
            Giros(control.Hardware);
            return 0;
        }

        // Every fan of that chip or card that is turning.
        static void Giros(IHardware h)
        {
            foreach (var s in h.Sensors)
                if (s.SensorType == SensorType.Fan && s.Value > 0)
                    Console.Write("{0} {1:0} rpm  ", s.Name, s.Value);
            Console.WriteLine();
        }
    }
}
