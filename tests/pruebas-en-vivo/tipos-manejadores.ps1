# Counts the kernel handles of a process by type, twice, to show which type is growing.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tipos-manejadores.ps1 -Nombre XeonControl.Ventana -Segundos 60
param([string]$Nombre = 'XeonControl.Ventana', [int]$Segundos = 60)
Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class Manejadores {
    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int clase, IntPtr buf, int largo, out int devuelto);
    // One entry of SYSTEM_HANDLE_INFORMATION_EX on 64-bit Windows is 40 bytes:
    // object (8), process id (8), handle value (8), access (4), back trace (2), type index (2), attributes (4), reserved (4).
    public static Dictionary<int, Dictionary<long, int>> Leer(int[] pids) {
        var r = new Dictionary<int, Dictionary<long, int>>();
        foreach (int p in pids) r[p] = new Dictionary<long, int>();
        int largo = 1 << 24; IntPtr buf = IntPtr.Zero;
        try {
            while (true) {
                buf = Marshal.AllocHGlobal(largo); int dev;
                int estado = NtQuerySystemInformation(64, buf, largo, out dev);
                if (estado == unchecked((int)0xC0000004)) { Marshal.FreeHGlobal(buf); buf = IntPtr.Zero; largo *= 2; continue; }
                if (estado != 0) throw new Exception("NtQuerySystemInformation: 0x" + estado.ToString("X"));
                break;
            }
            long n = Marshal.ReadInt64(buf);
            for (long i = 0; i < n; i++) {
                IntPtr e = new IntPtr(buf.ToInt64() + 16 + i * 40);
                int pid = (int)Marshal.ReadInt64(e, 8);
                Dictionary<long, int> d;
                if (r.TryGetValue(pid, out d)) d[Marshal.ReadInt64(e, 16)] = (ushort)Marshal.ReadInt16(e, 30);
            }
        } finally { if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf); }
        return r;
    }
    [DllImport("kernel32.dll")] public static extern IntPtr OpenThread(uint acceso, bool hereda, uint id);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] public static extern IntPtr CreateWaitableTimer(IntPtr a, bool manual, string nombre);
    [DllImport("kernel32.dll")] public static extern IntPtr CreateIoCompletionPort(IntPtr archivo, IntPtr puerto, UIntPtr clave, uint hilos);
}
'@
# Known handles of this process give each type index its name.
$yo = $PID; $nombres = @{}
$conocidos = @{}
$ev = New-Object System.Threading.ManualResetEvent $false; $conocidos['Evento'] = $ev.SafeWaitHandle.DangerousGetHandle().ToInt64()
$mu = New-Object System.Threading.Mutex; $conocidos['Mutex'] = $mu.SafeWaitHandle.DangerousGetHandle().ToInt64()
$se = New-Object System.Threading.Semaphore 1, 1; $conocidos['Semaforo'] = $se.SafeWaitHandle.DangerousGetHandle().ToInt64()
$cl = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software'); $conocidos['Clave de registro'] = $cl.Handle.DangerousGetHandle().ToInt64()
$ar = [System.IO.File]::Open($PSCommandPath, 'Open', 'Read', 'ReadWrite'); $conocidos['Archivo o tuberia'] = $ar.SafeFileHandle.DangerousGetHandle().ToInt64()
$mm = [System.IO.MemoryMappedFiles.MemoryMappedFile]::CreateNew($null, 4096); $conocidos['Seccion de memoria'] = $mm.SafeMemoryMappedFileHandle.DangerousGetHandle().ToInt64()
$conocidos['Hilo'] = [Manejadores]::OpenThread(0x0800, $false, [Manejadores]::GetCurrentThreadId()).ToInt64()
$conocidos['Proceso'] = [System.Diagnostics.Process]::GetCurrentProcess().Handle.ToInt64()
$conocidos['Token'] = [System.Security.Principal.WindowsIdentity]::GetCurrent().Token.ToInt64()
$conocidos['Temporizador'] = [Manejadores]::CreateWaitableTimer([IntPtr]::Zero, $false, $null).ToInt64()
$conocidos['Puerto de finalizacion'] = [Manejadores]::CreateIoCompletionPort([IntPtr](-1), [IntPtr]::Zero, [UIntPtr]::Zero, 0).ToInt64()

$objetivo = (Get-Process $Nombre | Select-Object -First 1).Id
function Foto {
    $r = [Manejadores]::Leer(@($objetivo, $yo))
    foreach ($k in $conocidos.Keys) { if ($r[$yo].ContainsKey($conocidos[$k])) { $nombres[$r[$yo][$conocidos[$k]]] = $k } }
    $cuenta = @{}; foreach ($t in $r[$objetivo].Values) { $cuenta[$t] = 1 + [int]$cuenta[$t] }
    $cuenta
}
$a = Foto; Start-Sleep -Seconds $Segundos; $b = Foto
"proceso $Nombre ($objetivo), $Segundos s entre las dos cuentas"
foreach ($t in ($b.Keys | Sort-Object)) {
    $n = if ($nombres.ContainsKey($t)) { $nombres[$t] } else { "tipo $t" }
    $d = $b[$t] - [int]$a[$t]
    "{0,-24} {1,5} -> {2,5}  {3}" -f $n, [int]$a[$t], $b[$t], $(if ($d -ne 0) { "({0:+0;-0})" -f $d } else { '' })
}
