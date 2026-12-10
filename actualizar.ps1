# Builds Xeon Control and updates the copy installed on this PC.
# Run from an administrator PowerShell: powershell -NoProfile -ExecutionPolicy Bypass -File actualizar.ps1
$ErrorActionPreference = 'Stop'
$dir = $PSScriptRoot
$dest = 'C:\Program Files\XeonControl'
$anterior = 'C:\Program Files\XeonControl.anterior'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$dotnet = "$env:LOCALAPPDATA\dotnet-sdk\dotnet.exe"

foreach ($p in 'src\nucleo', 'src\servicio', 'src\ventana', 'src\sonda', 'tests\nucleo.pruebas') {
    & $dotnet build "$dir\$p" -c Release | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "No compila: $p" }
}

$archivos = @{
    'src\servicio' = @(
        'XeonControl.Servicio.exe', 'XeonControl.Servicio.exe.config', 'XeonControl.Nucleo.dll',
        'BlackSharp.Core.dll', 'DiskInfoToolkit.dll', 'HidSharp.dll', 'LibreHardwareMonitorLib.dll',
        'RAMSPDToolkit-NDD.dll', 'System.Buffers.dll', 'System.CodeDom.dll', 'System.Memory.dll',
        'System.Numerics.Vectors.dll', 'System.Runtime.CompilerServices.Unsafe.dll',
        'System.Security.AccessControl.dll', 'System.Security.Principal.Windows.dll', 'System.Threading.AccessControl.dll'
    )
    'src\ventana' = @('XeonControl.Ventana.exe', 'XeonControl.Ventana.exe.config', 'XeonControl.Nucleo.dll')
}
foreach ($p in $archivos.Keys) {
    foreach ($nombre in $archivos[$p]) {
        $fichero = "$dir\$p\bin\Release\net48\$nombre"
        if (!(Test-Path -LiteralPath $fichero -PathType Leaf) -or (Get-Item -LiteralPath $fichero).Length -eq 0) {
            throw "Falta un archivo de la compilacion o esta vacio: $fichero"
        }
    }
}

# The two build outputs will share one installed copy of the core.
$a = Get-FileHash "$dir\src\servicio\bin\Release\net48\XeonControl.Nucleo.dll"
$b = Get-FileHash "$dir\src\ventana\bin\Release\net48\XeonControl.Nucleo.dll"
if ($a.Hash -ne $b.Hash) { throw 'servicio y ventana llevan versiones distintas de XeonControl.Nucleo.dll' }

function Copiar-Instalacion($origen, $destino) {
    if (!(Test-Path -LiteralPath $origen -PathType Container)) { throw "No existe la instalacion $origen" }
    # Mirror the whole directory, including hidden files and removal of any partial update.
    & robocopy.exe $origen $destino /MIR /IS /IT /XJ /R:1 /W:1 /NFL /NDL /NJH /NJS | Out-Null
    if ($LASTEXITCODE -lt 0 -or $LASTEXITCODE -ge 8) { throw "Fallo al copiar $origen a $destino (robocopy $LASTEXITCODE)." }
}

function Obtener-Ventana {
    Get-Process XeonControl.Ventana -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq "$dest\XeonControl.Ventana.exe" }
}

function Detener-Version {
    foreach ($ventana in (Obtener-Ventana)) {
        if (!$ventana.HasExited) { $ventana.Kill() }
        if (!$ventana.WaitForExit(5000)) { throw 'No se pudo cerrar la ventana.' }
    }
    $servicio = Get-Service XeonControl
    if ($servicio.Status -ne 'Stopped') {
        if ($servicio.Status -ne 'StopPending') { $servicio.Stop() }
        $servicio.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(15))
    }
    # Windows reports 'Stopped' before the service process has exited, and its files stay locked
    # until it does (the first install on 2026-11-25 failed on that and rolled back).
    foreach ($proceso in (Get-Process XeonControl.Servicio -ErrorAction SilentlyContinue)) {
        if (!$proceso.WaitForExit(15000)) { throw 'El proceso del servicio no ha terminado 15 s despues de pararlo.' }
    }
}

function Iniciar-Version {
    $servicio = Get-Service XeonControl
    if ($servicio.Status -notin 'Running', 'StartPending') { $servicio.Start() }
    # Explorer launches the tray program in the desktop user's session.
    Start-Process -FilePath explorer.exe -ArgumentList ('"{0}\XeonControl.Ventana.exe"' -f $dest)
}

function Tiempo-Restante($reloj) {
    [Math]::Max(0, 15000 - [int]$reloj.ElapsedMilliseconds)
}

function Pedir-Estado($reloj) {
    $cliente = [IO.Pipes.NamedPipeClientStream]::new('.', 'XeonControl', 'InOut', 'Asynchronous')
    try {
        $cliente.Connect([Math]::Min(1000, (Tiempo-Restante $reloj)))
        $orden = [Text.Encoding]::UTF8.GetBytes("estado`n")
        if (!$cliente.WriteAsync($orden, 0, $orden.Length).Wait((Tiempo-Restante $reloj))) {
            throw 'La tuberia no acepta la peticion de estado.'
        }
        $lector = [IO.StreamReader]::new($cliente, [Text.Encoding]::UTF8)
        $lectura = $lector.ReadLineAsync()
        if (!$lectura.Wait((Tiempo-Restante $reloj))) { throw 'La tuberia no responde a estado.' }
        $lectura.Result
    }
    finally { $cliente.Dispose() }
}

function Comprobar-Salud {
    # Match Estado.ATexto, allowing absent optional sensors.
    $numero = '-?[0-9]+(?:\.[0-9]+)?'
    $formato = '\Amodo=(?:automatico|noche|silencioso|normal|rendimiento|turbo);grafica=(?:sola|60|80|100);control=[01];seguridad=[01]'
    $formato += ";cpu=(?<cpu>$numero);nucleos=(?:$numero(?:,$numero)*)?"
    foreach ($campo in 'uso','pedido','ventilador','rpm','gpu','gpuUso','gpuVentilador','gpuRpm') {
        $formato += ";$campo=(?:$numero)?"
    }
    $formato += ';luces=[01]?\z'
    $reloj = [Diagnostics.Stopwatch]::StartNew()
    $motivo = 'Tiempo de espera agotado.'
    do {
        try {
            if ((Get-Service XeonControl).Status -ne 'Running') { throw 'El servicio no esta en marcha.' }
            $estado = Pedir-Estado $reloj
            if (!($estado -cmatch $formato) -or [double]$Matches.cpu -lt 5 -or [double]$Matches.cpu -gt 110) {
                throw 'La tuberia no ha devuelto un estado con temperatura valida.'
            }
            if (!(Obtener-Ventana)) { throw 'La ventana no ha arrancado.' }
            if ((Get-Service XeonControl).Status -ne 'Running') { throw 'El servicio ha dejado de estar en marcha.' }
            if ((Tiempo-Restante $reloj) -le 0) { throw 'El estado ha llegado fuera de plazo.' }
            Write-Host "Servicio en marcha. $estado"
            return
        }
        catch { $motivo = $_.Exception.Message }
        Start-Sleep -Milliseconds ([Math]::Min(200, (Tiempo-Restante $reloj)))
    } while ((Tiempo-Restante $reloj) -gt 0)
    throw "No se pudo confirmar la salud en 15 s. $motivo"
}

# A failed build or backup leaves the running installation in place.
Copiar-Instalacion $dest $anterior
try {
    Detener-Version
    foreach ($p in 'src\servicio', 'src\ventana') {
        foreach ($nombre in $archivos[$p]) {
            Copy-Item -LiteralPath "$dir\$p\bin\Release\net48\$nombre" -Destination $dest -Force
        }
    }
    if ((Get-FileHash "$dest\XeonControl.Nucleo.dll").Hash -ne $a.Hash) { throw 'La DLL instalada no coincide con la compilada.' }
    Iniciar-Version
    Comprobar-Salud
}
catch {
    $fallo = $_.Exception.Message
    Write-Warning "Ha fallado la actualizacion: $fallo. Se intentara recuperar la version anterior."
    $restaurada = $false
    try {
        Detener-Version
        Copiar-Instalacion $anterior $dest
        $restaurada = $true
    }
    catch { Write-Warning "Fallo al restaurar la copia anterior: $($_.Exception.Message). Se intentara arrancar lo instalado." }
    try {
        Iniciar-Version
        Comprobar-Salud
        if ($restaurada) { Write-Host 'La version anterior se ha restaurado y responde.' }
    }
    catch { Write-Warning "Fallo al arrancar o comprobar la salud tras la recuperacion: $($_.Exception.Message)" }
    exit 1
}
exit 0
