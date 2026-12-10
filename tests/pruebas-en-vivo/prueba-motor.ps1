# Hard test of the live Xeon Control engine. Prints one OK / FALLO line per check.
$ErrorActionPreference = 'Continue'
$dest = 'C:\Program Files\XeonControl'
Add-Type -Path "$dest\XeonControl.Nucleo.dll"
Add-Type -ReferencedAssemblies "$dest\XeonControl.Nucleo.dll" -TypeDefinition @'
using System; using System.Diagnostics; using System.IO.Pipes; using System.Threading; using System.Threading.Tasks;
using XeonControl.Nucleo;
public static class Estres {
    public static string Seguidas(int n) { int mal = 0; var r = Stopwatch.StartNew();
        for (int i = 0; i < n; i++) { try { if (!ClienteTuberia.Pedir("XeonControl", "estado", 3000).StartsWith("modo=")) mal++; } catch { mal++; } }
        return mal + " fallos de " + n + " en " + r.ElapsedMilliseconds + " ms"; }
    public static string Paralelas(int n) { int mal = 0; var r = Stopwatch.StartNew();
        Parallel.For(0, n, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i => { try { if (!ClienteTuberia.Pedir("XeonControl", "estado", 8000).StartsWith("modo=")) Interlocked.Increment(ref mal); } catch { Interlocked.Increment(ref mal); } });
        return mal + " fallos de " + n + " en " + r.ElapsedMilliseconds + " ms"; }
    public static string Mudo() { using (var c = new NamedPipeClientStream(".", "XeonControl", PipeDirection.InOut)) { c.Connect(2000); var r = Stopwatch.StartNew(); string s; try { s = ClienteTuberia.Pedir("XeonControl", "estado", 8000).Substring(0, 5); } catch (Exception e) { s = e.GetType().Name; } return s + " en " + r.ElapsedMilliseconds + " ms"; } }
    public static string Enorme(int megas) { try { using (var c = new NamedPipeClientStream(".", "XeonControl", PipeDirection.InOut)) { c.Connect(2000); var b = new byte[1 << 20]; for (int i = 0; i < b.Length; i++) b[i] = 65; var r = Stopwatch.StartNew(); for (int i = 0; i < megas; i++) c.Write(b, 0, b.Length); return "enviados " + megas + " MB en " + r.ElapsedMilliseconds + " ms sin corte"; } } catch (Exception e) { return "cortado: " + e.GetType().Name; } }
    public static string Fugaz() { using (var mudo = new NamedPipeClientStream(".", "XeonControl", PipeDirection.InOut)) { mudo.Connect(2000); using (var f = new NamedPipeClientStream(".", "XeonControl", PipeDirection.InOut)) { f.Connect(2000); } Thread.Sleep(2500); } try { return ClienteTuberia.Pedir("XeonControl", "estado", 4000).Substring(0, 5); } catch (Exception e) { return e.GetType().Name; } }
    public static string Sordo() { using (var s = new NamedPipeClientStream(".", "XeonControl", PipeDirection.InOut)) { s.Connect(2000); var b = System.Text.Encoding.UTF8.GetBytes("estado\n"); s.Write(b, 0, b.Length); Thread.Sleep(300); var r = Stopwatch.StartNew(); string t; try { t = ClienteTuberia.Pedir("XeonControl", "estado", 4000).Substring(0, 5); } catch (Exception e) { t = e.GetType().Name; } return t + " en " + r.ElapsedMilliseconds + " ms"; } }
    public static void Carga(int hilos, int segundos) { var fin = DateTime.UtcNow.AddSeconds(segundos);
        for (int i = 0; i < hilos; i++) new Thread(() => { double x = 1; while (DateTime.UtcNow < fin) { for (int k = 0; k < 100000; k++) x = Math.Sqrt(x + k); } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start(); }
}
'@
function Pedir([string]$t) { try { [XeonControl.Nucleo.ClienteTuberia]::Pedir('XeonControl', $t, 3000) } catch { 'EXCEPCION ' + $_.Exception.Message } }
function Est { $t = Pedir 'estado'; if ($t -like 'modo=*') { [XeonControl.Nucleo.Estado]::DeTexto($t) } else { $null } }
function Corto([string]$s, [int]$n) { if ($s.Length -gt $n) { $s.Substring(0, $n) + '...' } else { $s } }
$script:fallos = 0
function P($nombre, $ok, $detalle) { if (-not $ok) { $script:fallos++ }; '{0} {1}: {2}' -f $(if ($ok) { 'OK   ' } else { 'FALLO' }), $nombre, $detalle }
function Servicio { Get-CimInstance Win32_Service -Filter "Name='XeonControl'" }
function Recursos { $p = Get-Process -Id (Servicio).ProcessId; '{0} manejadores, {1} MB' -f $p.HandleCount, [int]($p.WorkingSet64 / 1MB) }

$e = Est
P 'estado inicial' ($e -and $e.Control -and $e.Nucleos.Length -eq 18 -and $e.Cpu -gt 25 -and $e.Cpu -lt 80 -and $e.Rpm -gt 300) "modo $($e.Modo) cpu $($e.Cpu) pedido $($e.Pedido) vent $($e.Ventilador) rpm $([int]$e.Rpm)"
"     recursos del motor al empezar: $(Recursos)"

foreach ($t in 'modo raro', 'baila', '', 'modo', 'grafica 55', 'modo noche; modo turbo', ('x' * 5000)) {
    $r = Pedir $t
    P "peticion invalida '$(Corto $t 22)'" ($r -like 'error*') (Corto $r 45)
}

foreach ($m in 'noche', 'silencioso', 'automatico', 'normal', 'rendimiento', 'turbo') {
    # The fan value read back is the one written a tick earlier, so it is compared with both.
    $r = Pedir "modo $m"; Start-Sleep 4; $e1 = Est; Start-Sleep -Milliseconds 1300; $e = Est; $mo = [XeonControl.Nucleo.Modo]::Buscar($m)
    $ok = $r -eq 'ok' -and $e.Modo -eq $m -and $e.Pedido -ge ($mo.Minimo - 0.01) -and $e.Pedido -le 100.01 -and ([Math]::Abs($e.Ventilador - $e.Pedido) -le 1.5 -or [Math]::Abs($e.Ventilador - $e1.Pedido) -le 1.5)
    if ($e.Cpu -le ($mo.HastaTemperatura - 3)) { $ok = $ok -and [Math]::Abs($e.Pedido - $mo.Minimo) -lt 0.01 }
    P "modo $m" $ok "cpu $($e.Cpu) pedido $($e.Pedido) vent $($e.Ventilador) rpm $([int]$e.Rpm)"
}
$null = Pedir 'modo automatico'

foreach ($g in '60', '80', '100', 'sola') {
    $r = Pedir "grafica $g"; Start-Sleep 5; $e = Est
    $ok = $r -eq 'ok' -and $e.Grafica -eq $g
    if ($g -eq 'sola') { $ok = $ok -and $e.GpuVentilador -lt 60 } else { $ok = $ok -and [Math]::Abs($e.GpuVentilador - [int]$g) -le 2 }
    P "grafica $g" $ok "gpu $($e.Gpu) vent $($e.GpuVentilador) rpm $([int]$e.GpuRpm)"
}

foreach ($l in 'no', 'si') {
    $r = Pedir "luces $l"; Start-Sleep 2; $e = Est
    P "luces $l" ($r -eq 'ok' -and $e.Luces -eq ($l -eq 'si') -and (Get-Content C:\ProgramData\XeonControl\ajustes.txt -Raw) -match "luces=$(if ($l -eq 'si') { 1 } else { 0 })") "respuesta '$r', estado $($e.Luces)"
}
$r = Pedir 'luces quizas'; P 'luces con una opcion rara' ($r -like 'error*') $r

$null = Pedir 'modo silencioso'; Restart-Service XeonControl -WarningAction SilentlyContinue; Start-Sleep 8; $e = Est
P 'recuerda el modo tras reiniciar el servicio' ($e -and $e.Modo -eq 'silencioso' -and $e.Control) "modo $($e.Modo) control $($e.Control)"
P 'tras reiniciar vuelve a poner las luces' ($e.Luces -eq $true) "estado $($e.Luces)"
$null = Pedir 'modo automatico'

$pid1 = (Servicio).ProcessId
Stop-Process -Id $pid1 -Force; $t0 = Get-Date; $vuelve = $null
for ($i = 0; $i -lt 40; $i++) { Start-Sleep 1; $e2 = Est; if ($e2 -and $e2.Control) { $vuelve = [int]((Get-Date) - $t0).TotalSeconds; break } }
$pid2 = (Servicio).ProcessId
P 'vuelve solo si el motor muere' ($vuelve -ne $null -and $pid2 -ne $pid1 -and $pid2 -ne 0) "manda otra vez a los $vuelve s (proceso $pid1 -> $pid2), modo $($e2.Modo)"

$r = [Estres]::Seguidas(300); P '300 peticiones seguidas' ($r -like '0 fallos*') $r
$r = [Estres]::Paralelas(200); P '200 peticiones, 16 a la vez' ($r -like '0 fallos*') $r
$r = [Estres]::Mudo(); P 'un cliente mudo no bloquea a los demas' ($r -like 'modo=*') $r
$r = [Estres]::Fugaz(); P 'un cliente que conecta y se va no tumba la tuberia' ($r -like 'modo=*') $r
$r = [Estres]::Sordo(); P 'un cliente que no lee su respuesta no retiene al motor' ($r -like 'modo=*') $r
$antes = (Get-Process -Id (Servicio).ProcessId).WorkingSet64
$r = [Estres]::Enorme(200); $pico = (Get-Process -Id (Servicio).ProcessId).WorkingSet64; Start-Sleep 3
$e = Est
P 'peticion gigante sin fin de linea' ($e -and $e.Control -and ($pico - $antes) -lt 20MB) "$r; memoria del motor +$([int](($pico - $antes) / 1MB)) MB; motor responde: $([bool]$e)"
$r = [Estres]::Seguidas(2000); P '2000 peticiones mas' ($r -like '0 fallos*') $r
$pr = Get-Process -Id (Servicio).ProcessId
# Right after the parallel requests the thread pool is still large; it shrinks within a minute.
P 'sin fugas tras el estres' ($pr.HandleCount -lt 750 -and $pr.Threads.Count -lt 80 -and $pr.WorkingSet64 -lt 120MB) "$($pr.HandleCount) manejadores, $($pr.Threads.Count) hilos, $([int]($pr.WorkingSet64 / 1MB)) MB"

# Load response: 8 s calm, 25 s of load on 18 threads, 22 s calm again.
$serie = @(); $maxSub = 0; $maxBaj = 0; $previo = $null; $p0 = $null; $pMax = 0
for ($s = 0; $s -lt 55; $s++) {
    if ($s -eq 8) { [Estres]::Carga(18, 25) }
    $e = Est
    if ($e -and $e.Pedido -ne $null) {
        if ($s -eq 7) { $p0 = $e.Pedido }
        if ($previo -ne $null -and -not $e.Seguridad) { $d = $e.Pedido - $previo; if ($d -gt $maxSub) { $maxSub = $d }; if (-$d -gt $maxBaj) { $maxBaj = -$d } }
        if ($s -ge 8 -and $s -lt 34 -and $e.Pedido -gt $pMax) { $pMax = $e.Pedido }
        $previo = $e.Pedido; $serie += ('{0:0}/{1:0}' -f $e.Cpu, $e.Pedido)
    } else { $serie += '?' }
    Start-Sleep -Milliseconds 950
}
"     carga (temperatura/ventilador cada segundo; carga del segundo 8 al 33):"
"     $($serie -join ' ')"
P 'sube con la carga' ($pMax -ge $p0 + 8) "de $p0 % a $pMax %"
P 'nunca sube mas de 10 % por segundo' ($maxSub -le 10.05) "mayor subida $maxSub"
P 'nunca baja mas de 1 % por segundo' ($maxBaj -le 1.05) "mayor bajada $maxBaj"

$null = Pedir 'modo automatico'; $null = Pedir 'grafica sola'; Start-Sleep 2; $e = Est
P 'estado final' ($e.Modo -eq 'automatico' -and $e.Grafica -eq 'sola' -and $e.Control) "modo $($e.Modo) grafica $($e.Grafica) cpu $($e.Cpu) vent $($e.Ventilador)"
$errores = @(Get-Content C:\ProgramData\XeonControl\registro.txt -Tail 80 | Where-Object { $_ -match 'Error|perdida' })
P 'registro sin errores' ($errores.Count -eq 0) "$($errores.Count) lineas de error; $($errores | Select-Object -First 2)"
"TOTAL: $script:fallos fallo(s)"
