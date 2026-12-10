# Drives the Xeon Control tray program with window messages (the real mouse is not moved).
# One step per run: powershell -File prueba-ventana.ps1 -Paso <name>
param([string]$Paso, [int]$X = 0, [int]$Y = 0)
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices; using System.Text;
public static class W {
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    public class V {
        public IntPtr H; public string Clase, Titulo; public bool Visible; public int X, Y, Ancho, Alto;
        public override string ToString() { return H.ToInt64().ToString("X") + " [" + Clase + "] '" + Titulo + "' " + (Visible ? "VISIBLE" : "oculta") + " " + X + "," + Y + " " + Ancho + "x" + Alto; }
    }
    public static List<V> Ventanas(int pid) {
        var lista = new List<V>();
        EnumWindows((h, l) => {
            uint p; GetWindowThreadProcessId(h, out p);
            if (p == (uint)pid) {
                var c = new StringBuilder(256); GetClassName(h, c, 256);
                var t = new StringBuilder(256); GetWindowText(h, t, 256);
                RECT r; GetWindowRect(h, out r);
                lista.Add(new V { H = h, Clase = c.ToString(), Titulo = t.ToString(), Visible = IsWindowVisible(h), X = r.L, Y = r.T, Ancho = r.R - r.L, Alto = r.B - r.T });
            }
            return true;
        }, IntPtr.Zero);
        return lista;
    }
    [StructLayout(LayoutKind.Sequential)] public struct PUNTO { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct ULTIMA { public uint Tam; public uint Tick; }
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out PUNTO p);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref ULTIMA u);
    // Milliseconds since the last real or injected keyboard or mouse input.
    public static int Inactivo() { var u = new ULTIMA(); u.Tam = 8; GetLastInputInfo(ref u); return unchecked((int)((uint)Environment.TickCount - u.Tick)); }
    // A real click: moves the cursor and injects the buttons, as the owner's hand would.
    // A real drag: press at the first point, move in steps to the second, release.
    public static void ArrastreReal(int x1, int y1, int x2, int y2) {
        SetCursorPos(x1, y1); System.Threading.Thread.Sleep(150);
        mouse_event(0x2u, 0, 0, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(80);
        for (int i = 1; i <= 10; i++) { SetCursorPos(x1 + (x2 - x1) * i / 10, y1 + (y2 - y1) * i / 10); System.Threading.Thread.Sleep(30); }
        mouse_event(0x4u, 0, 0, 0, UIntPtr.Zero);
    }
    public static void ClicReal(int x, int y, bool derecho) {
        SetCursorPos(x, y); System.Threading.Thread.Sleep(150);
        mouse_event(derecho ? 0x8u : 0x2u, 0, 0, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(60);
        mouse_event(derecho ? 0x10u : 0x4u, 0, 0, 0, UIntPtr.Zero);
    }
    [DllImport("user32.dll")] static extern uint GetGuiResources(IntPtr proceso, uint tipo);
    public static string Recursos(int pid) {
        var p = System.Diagnostics.Process.GetProcessById(pid);
        return p.HandleCount + " manejadores, " + GetGuiResources(p.Handle, 0) + " GDI, " + GetGuiResources(p.Handle, 1) + " USER, " + (p.PrivateMemorySize64 >> 20) + " MB";
    }
    public static string TituloDe(IntPtr h) { var t = new StringBuilder(256); GetWindowText(h, t, 256); return t.ToString(); }
    // A click at client coordinates of a window, without moving the real mouse.
    public static void Clic(IntPtr h, int x, int y) {
        IntPtr l = (IntPtr)((y << 16) | (x & 0xFFFF));
        PostMessage(h, 0x200, IntPtr.Zero, l); PostMessage(h, 0x201, (IntPtr)1, l); PostMessage(h, 0x202, IntPtr.Zero, l);
    }
    // What the taskbar sends to a WinForms NotifyIcon window on a left (0) or right (1) click.
    public static void Bandeja(IntPtr h, int boton) {
        int baja = boton == 0 ? 0x201 : 0x204, sube = boton == 0 ? 0x202 : 0x205;
        PostMessage(h, 0x800, IntPtr.Zero, (IntPtr)baja); PostMessage(h, 0x800, IntPtr.Zero, (IntPtr)sube);
    }
    public static void Tecla(IntPtr h, int codigo) { PostMessage(h, 0x100, (IntPtr)codigo, IntPtr.Zero); PostMessage(h, 0x101, (IntPtr)codigo, IntPtr.Zero); }
    public static void Captura(int x, int y, int ancho, int alto, string ruta) {
        using (var b = new Bitmap(ancho, alto)) { using (var g = Graphics.FromImage(b)) g.CopyFromScreen(x, y, 0, 0, new Size(ancho, alto)); b.Save(ruta, ImageFormat.Png); }
    }
}
'@
[void][W]::SetProcessDPIAware()
$exe = 'C:\Program Files\XeonControl\XeonControl.Ventana.exe'
$sp = Join-Path $env:TEMP "xeon-control-pruebas"; if (-not (Test-Path $sp)) { [void](New-Item -ItemType Directory $sp) }
function Proc { Get-Process XeonControl.Ventana -ErrorAction SilentlyContinue | Select-Object -First 1 }
function Vent { [W]::Ventanas((Proc).Id) }
function Panel { Vent | Where-Object { $_.Titulo -eq 'Xeon Control' -and $_.Ancho -gt 200 } | Select-Object -First 1 }
function Iconos { Vent | Where-Object { -not $_.Visible -and $_.Titulo -eq '' -and $_.Clase -like 'WindowsForms10.Window.0.*' -and $_.Ancho -lt 200 } }
function Pedir([string]$t) { (& 'C:\Program Files\XeonControl\XeonControl.Servicio.exe' pedir $t.Split(' ')) -join '' }
function Campo([string]$nombre) { ((Pedir 'estado') -split ';' | Where-Object { $_ -like "$nombre=*" }) -replace '^[^=]*=', '' }
$script:fallos = 0
function P($nombre, $ok, $detalle) { if (-not $ok) { $script:fallos++ }; '{0} {1}: {2}' -f $(if ($ok) { 'OK   ' } else { 'FALLO' }), $nombre, $detalle }
function Abrir { $x = Start-Process $exe -PassThru -Wait; Start-Sleep -Milliseconds 900; $x.ExitCode }
function CapturaPanel([string]$nombre) { $pa = Panel; if ($pa -and $pa.Visible) { [W]::Captura($pa.X, $pa.Y, $pa.Ancho, $pa.Alto, "$sp\$nombre") } }
$pantalla = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
# Centre of the tray icon whose tooltip matches, read from the taskbar itself.
function PosIcono([string]$patron) {
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
    $AE = [System.Windows.Automation.AutomationElement]
    $barra = $AE::RootElement.FindFirst('Children', (New-Object System.Windows.Automation.PropertyCondition($AE::ClassNameProperty, 'Shell_TrayWnd')))
    foreach ($e in $barra.FindAll('Descendants', [System.Windows.Automation.Condition]::TrueCondition)) {
        if ($e.Current.Name -match $patron) { $r = $e.Current.BoundingRectangle; return @([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)) }
    }
}

switch ($Paso) {
    'descubrir' {
        $p = Proc; "proceso $($p.Id), $([int]($p.WorkingSet64 / 1MB)) MB, $($p.HandleCount) manejadores"
        '--- ventanas con el panel escondido'; Vent | ForEach-Object { "$_" }
        "en primer plano antes: '$([W]::TituloDe([W]::GetForegroundWindow()))'"
        $codigo = Abrir; "segunda copia: codigo $codigo; procesos: $(@(Get-Process XeonControl.Ventana).Count)"
        "panel: $(Panel)"; "en primer plano ahora: '$([W]::TituloDe([W]::GetForegroundWindow()))'"
        CapturaPanel 'ui-panel.png'
        "pantalla $($pantalla.Width)x$($pantalla.Height)"
        [W]::Captura($pantalla.Width - 520, $pantalla.Height - 60, 520, 60, "$sp\ui-barra.png")
        '--- iconos candidatos'; Iconos | ForEach-Object { "$_" }
    }
    'temperaturas' {
        # Expects the panel open on the settings view. Turns both temperature switches on.
        $pref = "$env:APPDATA\XeonControl\ventana.txt"
        "recursos antes: $([W]::Recursos((Proc).Id))"
        [W]::Clic((Panel).H, 304, 112); Start-Sleep -Milliseconds 800
        P 'interruptor del procesador: se guarda y crea su icono' ((Get-Content $pref -Raw) -match 'trayCpu=1' -and @(Iconos | Where-Object { $_.Ancho -gt 100 }).Count -eq 2) "iconos: $(@(Iconos | Where-Object { $_.Ancho -gt 100 }).Count)"
        [W]::Clic((Panel).H, 304, 167); Start-Sleep -Milliseconds 800
        P 'interruptor de la grafica: se guarda y crea su icono' ((Get-Content $pref -Raw) -match 'trayGpu=1' -and @(Iconos | Where-Object { $_.Ancho -gt 100 }).Count -eq 3) "iconos: $(@(Iconos | Where-Object { $_.Ancho -gt 100 }).Count)"
        CapturaPanel 'ui-ajustes2.png'
        Start-Sleep 4
        $claves = @(Get-ChildItem 'HKCU:\Control Panel\NotifyIconSettings' | ForEach-Object { Get-ItemProperty $_.PSPath } | Where-Object { $_.ExecutablePath -like '*XeonControl.Ventana.exe' })
        P 'los tres iconos quedan fijados junto al reloj' ($claves.Count -ge 3 -and @($claves | Where-Object { $_.IsPromoted -ne 1 }).Count -eq 0) "$($claves.Count) entradas, fijadas: $(@($claves | Where-Object { $_.IsPromoted -eq 1 }).Count)"
        try {
            Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
            $AE = [System.Windows.Automation.AutomationElement]
            $barra = $AE::RootElement.FindFirst('Children', (New-Object System.Windows.Automation.PropertyCondition($AE::ClassNameProperty, 'Shell_TrayWnd')))
            foreach ($e in $barra.FindAll('Descendants', [System.Windows.Automation.Condition]::TrueCondition)) {
                $n = $e.Current.Name
                if ($n -match 'Xeon|Procesador|Gr.fica') { $r = $e.Current.BoundingRectangle; "     en la barra: '$n' en $([int]$r.X),$([int]$r.Y) $([int]$r.Width)x$([int]$r.Height)" }
            }
        } catch { "     (no se pudo leer la barra: $($_.Exception.Message))" }
        [W]::Captura($pantalla.Width - 640, $pantalla.Height - 60, 640, 60, "$sp\ui-barra2.png")
        Get-Content $pref | ForEach-Object { "     $_" }
        "recursos despues: $([W]::Recursos((Proc).Id))"
        "TOTAL: $script:fallos fallo(s)"
    }
    'panel' {
        # Expects the panel open on the settings view with both temperature switches on.
        $pref = "$env:APPDATA\XeonControl\ventana.txt"
        function NIconos { @(Iconos | Where-Object { $_.Ancho -gt 100 }).Count }
        function Pulsa([int]$px, [int]$py) { [W]::Clic((Panel).H, $px, $py); Start-Sleep -Milliseconds 900 }
        Pulsa 304 112
        P 'apagar la temperatura del procesador quita su icono' ((Get-Content $pref -Raw) -match 'trayCpu=0' -and (NIconos) -eq 2) "iconos: $(NIconos)"
        Pulsa 304 112
        P 'encenderla otra vez lo devuelve' ((Get-Content $pref -Raw) -match 'trayCpu=1' -and (NIconos) -eq 3) "iconos: $(NIconos)"
        Pulsa 56 278
        Pulsa 231 527; $m = Campo 'modo'; P 'pulsar RENDIMIENTO' ($m -eq 'rendimiento') $m
        Start-Sleep -Milliseconds 600; CapturaPanel 'ui-manual.png'
        Pulsa 46 527; $m = Campo 'modo'; P 'pulsar NOCHE' ($m -eq 'noche') $m
        Pulsa 170 527; $m = Campo 'modo'; P 'pulsar NORMAL' ($m -eq 'normal') $m
        Pulsa 304 432; $m = Campo 'modo'; P 'interruptor Automatico: enciende' ($m -eq 'automatico') $m
        Start-Sleep -Milliseconds 1200
        Pulsa 304 432; $m = Campo 'modo'; P 'interruptor Automatico: apaga y vuelve al ultimo manual' ($m -eq 'normal') $m
        Start-Sleep -Milliseconds 1200
        Pulsa 304 432; $m = Campo 'modo'; P 'interruptor Automatico: enciende otra vez' ($m -eq 'automatico') $m
        Pulsa 131 739; $g = Campo 'grafica'; P 'grafica 60 %' ($g -eq '60') $g
        Pulsa 286 739; $g = Campo 'grafica'; P 'grafica 100 %' ($g -eq '100') $g
        Pulsa 53 739; $g = Campo 'grafica'; P 'grafica SOLA' ($g -eq 'sola') $g
        Pulsa 170 300; Pulsa 5 5; Pulsa 170 600
        P 'pulsar en zonas vacias no cambia nada' ((Campo 'modo') -eq 'automatico' -and (Campo 'grafica') -eq 'sola' -and (Panel).Visible) ''
        Start-Sleep -Milliseconds 600; CapturaPanel 'ui-final.png'
        Get-Content $pref | ForEach-Object { "     $_" }
        "TOTAL: $script:fallos fallo(s)"
    }
    'menu' {
        $ico = @(Iconos | Where-Object { $_.Ancho -gt 100 })[0]
        if ((Panel).Visible) { [W]::Tecla((Panel).H, 0x1B); Start-Sleep -Milliseconds 400 }
        [W]::Bandeja($ico.H, 1); Start-Sleep -Milliseconds 900
        $menu = Vent | Where-Object { $_.Visible -and $_.Titulo -ne 'Xeon Control' -and $_.Ancho -gt 60 } | Select-Object -First 1
        "menu: $menu"; "en primer plano: '$([W]::TituloDe([W]::GetForegroundWindow()))'"
        if ($menu) { [W]::Captura($menu.X, $menu.Y, $menu.Ancho, $menu.Alto, "$sp\ui-menu.png") }
    }
    'menu-clic' {
        $menu = Vent | Where-Object { $_.Visible -and $_.Titulo -ne 'Xeon Control' -and $_.Ancho -gt 60 } | Select-Object -First 1
        "menu: $menu; modo antes: $(Campo 'modo')"
        [W]::Clic($menu.H, $X, $Y); Start-Sleep -Milliseconds 900
        $queda = Vent | Where-Object { $_.Visible -and $_.Titulo -ne 'Xeon Control' -and $_.Ancho -gt 60 } | Select-Object -First 1
        "modo despues: $(Campo 'modo'); menu sigue abierto: $([bool]$queda); panel visible: $((Panel).Visible)"
    }
    'menu-todo' {
        # Expects the menu open. Item rows at 100 % scale: 14 Automatico, 36 Noche, 57 Silencioso,
        # 79 Normal, 101 Rendimiento, 122 Turbo, 149 Abrir, 171 Salir.
        function Menu { Vent | Where-Object { $_.Visible -and $_.Titulo -ne 'Xeon Control' -and $_.Ancho -gt 60 } | Select-Object -First 1 }
        function AbreMenu { $ico = @(Iconos | Where-Object { $_.Ancho -gt 100 })[0]; [W]::Bandeja($ico.H, 1); Start-Sleep -Milliseconds 900 }
        function Elige([int]$fila) { if (-not (Menu)) { AbreMenu }; [W]::Clic((Menu).H, 60, $fila); Start-Sleep -Milliseconds 900 }
        Elige 57; $m = Campo 'modo'; P 'menu: Silencioso' ($m -eq 'silencioso' -and -not (Menu)) "$m; menu cerrado: $(-not (Menu))"
        AbreMenu; $mn = Menu; if ($mn) { [W]::Captura($mn.X, $mn.Y, $mn.Ancho, $mn.Alto, "$sp\ui-menu2.png") }
        Elige 122; $m = Campo 'modo'; P 'menu: Turbo' ($m -eq 'turbo') $m
        Elige 36; $m = Campo 'modo'; P 'menu: Noche' ($m -eq 'noche') $m
        Elige 79; $m = Campo 'modo'; P 'menu: Normal' ($m -eq 'normal') $m
        Elige 101; $m = Campo 'modo'; P 'menu: Rendimiento' ($m -eq 'rendimiento') $m
        Elige 79; Start-Sleep -Milliseconds 2500
        Elige 14; $m = Campo 'modo'; P 'menu: Automatico' ($m -eq 'automatico') $m
        AbreMenu; [W]::Tecla((Menu).H, 0x1B); Start-Sleep -Milliseconds 600
        P 'Esc cierra el menu sin cambiar nada' (-not (Menu) -and (Campo 'modo') -eq 'automatico') ''
        if ((Panel).Visible) { [W]::Tecla((Panel).H, 0x1B); Start-Sleep -Milliseconds 400 }
        Elige 149; P 'menu: Abrir muestra el panel' (Panel).Visible ''
        [W]::Tecla((Panel).H, 0x1B); Start-Sleep -Milliseconds 400
        $id = (Proc).Id
        Elige 171; Start-Sleep -Milliseconds 1500
        P 'menu: Salir cierra el programa' (-not (Get-Process -Id $id -ErrorAction SilentlyContinue)) ''
        P 'el motor sigue mandando sin la ventana' ((Campo 'control') -eq '1') "modo $(Campo 'modo')"
        explorer.exe $exe; Start-Sleep 5
        $n = @(Iconos | Where-Object { $_.Ancho -gt 100 }).Count
        P 'al arrancar de nuevo vuelven los tres iconos guardados' ((Proc) -and $n -eq 3) "iconos: $n"
        P 'arranca sin privilegios de administrador y con el panel a la vista (arranque a mano)' (Panel).Visible ''
        [W]::Tecla((Panel).H, 0x1B); Start-Sleep -Milliseconds 400
        [W]::Captura($pantalla.Width - 640, $pantalla.Height - 60, 640, 60, "$sp\ui-barra3.png")
        Get-Content "$env:APPDATA\XeonControl\ventana.txt" | ForEach-Object { "     $_" }
        "TOTAL: $script:fallos fallo(s)"
    }
    'menu-repite' {
        function Menu { Vent | Where-Object { $_.Visible -and $_.Titulo -ne 'Xeon Control' -and $_.Ancho -gt 60 } | Select-Object -First 1 }
        $ico = @(Iconos | Where-Object { $_.Ancho -gt 100 })[0]; $bien = 0; $notas = @()
        for ($i = 1; $i -le $X; $i++) {
            $r = [System.Diagnostics.Stopwatch]::StartNew(); [W]::Bandeja($ico.H, 1); $mn = $null
            while ($r.ElapsedMilliseconds -lt 2000 -and -not $mn) { Start-Sleep -Milliseconds 40; $mn = Menu }
            $abre = $r.ElapsedMilliseconds
            if ($mn) {
                if ($i % 2) { [W]::Tecla($mn.H, 0x1B) } else { [W]::Clic($mn.H, 60, 14) }
                Start-Sleep -Milliseconds $Y
                if (Menu) { $notas += "vuelta ${i}: no se cerro" } else { $bien++ }
            } else { $notas += "vuelta ${i}: no se abrio (primer plano: '$([W]::TituloDe([W]::GetForegroundWindow()))')"; Start-Sleep -Milliseconds $Y }
            $tiempos += "$abre "
        }
        P "menu abierto y cerrado $X veces" ($bien -eq $X) "$bien bien; ms hasta abrir: $tiempos"
        $notas | ForEach-Object { "     $_" }
        "modo: $(Campo 'modo'); recursos: $([W]::Recursos((Proc).Id))"
    }
    'menu-espera' {
        # Opens the menu and watches, without touching it, whether it closes by itself.
        function Menu { Vent | Where-Object { $_.Visible -and $_.Titulo -ne 'Xeon Control' -and $_.Ancho -gt 60 } | Select-Object -First 1 }
        $ico = @(Iconos | Where-Object { $_.Ancho -gt 100 })[0]
        for ($i = 1; $i -le $Y; $i++) {
            if ($i -gt 1 -and $i % 2 -eq 0) { $null = Pedir 'modo normal' } elseif ($i -gt 1) { $null = Pedir 'modo automatico' }
            [W]::Bandeja($ico.H, 1); $r = [System.Diagnostics.Stopwatch]::StartNew(); $visto = $false; $fin = 'sigue abierto'
            while ($r.ElapsedMilliseconds -lt $X) {
                Start-Sleep -Milliseconds 40; $mn = Menu
                if ($mn) { $visto = $true } elseif ($visto) { $fin = "SE CERRO SOLO a los $($r.ElapsedMilliseconds) ms"; break }
            }
            if (-not $visto) { $fin = 'no llego a abrirse' }
            "vuelta ${i}: $fin (primer plano: '$([W]::TituloDe([W]::GetForegroundWindow()).Substring(0, [Math]::Min(25, [W]::TituloDe([W]::GetForegroundWindow()).Length)))')"
            $mn = Menu; if ($mn) { [W]::Tecla($mn.H, 0x1B); Start-Sleep -Milliseconds 400 }
        }
        $null = Pedir 'modo automatico'; "modo: $(Campo 'modo')"
    }
    'real' {
        # Real mouse clicks on the tray icons, done only while the owner is not touching the PC.
        function Menu { Vent | Where-Object { $_.Visible -and $_.Titulo -ne 'Xeon Control' -and $_.Ancho -gt 60 } | Select-Object -First 1 }
        function Primer { [W]::TituloDe([W]::GetForegroundWindow()) }
        Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
        $AE = [System.Windows.Automation.AutomationElement]
        $barra = $AE::RootElement.FindFirst('Children', (New-Object System.Windows.Automation.PropertyCondition($AE::ClassNameProperty, 'Shell_TrayWnd')))
        $pos = @{}
        foreach ($e in $barra.FindAll('Descendants', [System.Windows.Automation.Condition]::TrueCondition)) {
            $n = $e.Current.Name; $r = $e.Current.BoundingRectangle
            if ($n -match 'Xeon Control') { $pos.principal = @([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)) }
            elseif ($n -match '^Procesador') { $pos.cpu = @([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)) }
        }
        "icono principal en $($pos.principal -join ','); icono del procesador en $($pos.cpu -join ',')"
        if (-not $pos.principal) { 'no encuentro el icono en la barra'; return }
        $r = [System.Diagnostics.Stopwatch]::StartNew()
        while ([W]::Inactivo() -lt 3000 -and $r.ElapsedMilliseconds -lt 90000) { Start-Sleep -Milliseconds 200 }
        if ([W]::Inactivo() -lt 3000) { 'el dueno no deja de usar el PC: prueba real no hecha'; return }
        $cursor = New-Object W+PUNTO; [void][W]::GetCursorPos([ref]$cursor); $antes = [W]::GetForegroundWindow()
        if ((Panel).Visible) { [W]::Tecla((Panel).H, 0x1B); Start-Sleep -Milliseconds 300 }
        $px = $pos.principal[0]; $py = $pos.principal[1]

        [W]::ClicReal($px, $py, $true); Start-Sleep -Milliseconds 500; $mn = Menu
        P 'clic derecho real: sale el menu' ([bool]$mn) "$mn"
        if ($mn) { P 'el menu sale encima de la barra, dentro de la pantalla' ($mn.Y + $mn.Alto -le $py + 30 -and $mn.X + $mn.Ancho -le $pantalla.Width -and $mn.Y -ge 0) "en $($mn.X),$($mn.Y)" }
        $t = [System.Diagnostics.Stopwatch]::StartNew(); $cerro = $null
        while ($t.ElapsedMilliseconds -lt 5000) { Start-Sleep -Milliseconds 50; if (-not (Menu)) { $cerro = $t.ElapsedMilliseconds; break } }
        $tocado = [W]::Inactivo() -lt ($t.ElapsedMilliseconds - 300)
        P 'el menu aguanta abierto 5 s sin tocar nada' ($cerro -eq $null) "cerrado a los $cerro ms; el dueno toco algo: $tocado; primer plano: '$(Primer)'"
        if (-not (Menu)) { [W]::ClicReal($px, $py, $true); Start-Sleep -Milliseconds 500 }
        $mn = Menu; [W]::ClicReal($mn.X + 60, $mn.Y + 57, $false); Start-Sleep -Milliseconds 900
        $m = Campo 'modo'; P 'clic real en Silencioso' ($m -eq 'silencioso' -and -not (Menu)) $m
        [W]::ClicReal($px, $py, $true); Start-Sleep -Milliseconds 600
        $mn = Menu; if ($mn) { [W]::Captura($mn.X, $mn.Y, $mn.Ancho, $mn.Alto, "$sp\ui-menu2.png"); [W]::ClicReal($mn.X + 60, $mn.Y + 14, $false) }; Start-Sleep -Milliseconds 900
        $m = Campo 'modo'; P 'clic real en Automatico' ($m -eq 'automatico') $m

        [W]::ClicReal($px, $py, $false); Start-Sleep -Milliseconds 700
        P 'clic izquierdo real: sale el panel y toma el foco' ((Panel).Visible -and (Primer) -eq 'Xeon Control') "primer plano: '$(Primer)'"
        [W]::ClicReal($px, $py, $false); Start-Sleep -Milliseconds 700
        P 'segundo clic real en el icono: lo esconde (no reaparece)' (-not (Panel).Visible) ''
        [W]::ClicReal($px, $py, $false); Start-Sleep -Milliseconds 700
        P 'tercer clic real: sale otra vez' (Panel).Visible ''
        # Clicks anywhere else are left to the step real2, which checks its target first: a
        # click sent here to a fixed point once landed on the owner's game window.
        if ((Panel).Visible) { [W]::Tecla((Panel).H, 0x1B); Start-Sleep -Milliseconds 400 }
        if ($pos.cpu) { "para real2: -X $($pos.cpu[0]) -Y $($pos.cpu[1])" }
        [void][W]::SetCursorPos($cursor.X, $cursor.Y); [void][W]::SetForegroundWindow($antes)
        "modo final: $(Campo 'modo'); panel visible: $((Panel).Visible); menu abierto: $([bool](Menu))"
        "TOTAL: $script:fallos fallo(s)"
    }
    'real2' {
        # Second round of real clicks. Every click is checked to land on the tray icon, on the
        # open panel or on this script's own small window, never on the owner's programs.
        function Menu { Vent | Where-Object { $_.Visible -and $_.Titulo -ne 'Xeon Control' -and $_.Ancho -gt 60 } | Select-Object -First 1 }
        function Primer { [W]::TituloDe([W]::GetForegroundWindow()) }
        function Bombea([int]$ms) { $t = [System.Diagnostics.Stopwatch]::StartNew(); while ($t.ElapsedMilliseconds -lt $ms) { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20 } }
        $r = [System.Diagnostics.Stopwatch]::StartNew()
        while ([W]::Inactivo() -lt 3000 -and $r.ElapsedMilliseconds -lt 90000) { Start-Sleep -Milliseconds 200 }
        if ([W]::Inactivo() -lt 3000) { 'el dueno no deja de usar el PC: prueba real no hecha'; return }
        $cursor = New-Object W+PUNTO; [void][W]::GetCursorPos([ref]$cursor)
        if ((Panel).Visible) { [W]::Tecla((Panel).H, 0x1B); Start-Sleep -Milliseconds 400 }
        [W]::ClicReal($X, $Y, $false); Start-Sleep -Milliseconds 700; $pa = Panel
        P 'clic real en el icono de temperatura: abre el panel con foco' ($pa.Visible -and (Primer) -eq 'Xeon Control') "primer plano: '$(Primer)'"
        if ($pa.Visible) {
            [W]::ClicReal($pa.X + 170, $pa.Y + 300, $false); Start-Sleep -Milliseconds 500
            P 'clic real dentro del panel (zona vacia): sigue abierto' (Panel).Visible ''
            $f = New-Object System.Windows.Forms.Form
            $f.Text = 'prueba Xeon Control'; $f.TopMost = $true; $f.ShowInTaskbar = $false; $f.StartPosition = 'Manual'
            $f.Location = New-Object System.Drawing.Point(($pa.X - 400), ($pa.Y + 300)); $f.Size = New-Object System.Drawing.Size(260, 120)
            $f.Show(); Bombea 300
            [W]::ClicReal($f.Left + 130, $f.Top + 80, $false); Bombea 700
            P 'clic real en otra ventana: el panel se esconde solo' (-not (Panel).Visible) "primer plano: '$(Primer)'"
            [W]::ClicReal($X, $Y, $false); Bombea 700
            P 'y vuelve a abrirse con un clic en el icono' (Panel).Visible ''
            [W]::ClicReal($f.Left + 130, $f.Top + 80, $false); Bombea 150
            [W]::ClicReal($X, $Y, $false); Bombea 700
            P 'clic en el icono justo despues de perder el foco: se abre (no se queda a medias)' (Panel).Visible ''
            [W]::ClicReal($f.Left + 130, $f.Top + 80, $false); Bombea 600
            [W]::ClicReal($X, $Y, $true); Bombea 600
            P 'clic derecho real en el icono de temperatura: sale el menu' ([bool](Menu)) ''
            [W]::ClicReal($f.Left + 130, $f.Top + 80, $false); Bombea 600
            P 'clic real fuera del menu: se cierra' (-not (Menu)) ''
            $f.Close(); $f.Dispose()
        }
        [void][W]::SetCursorPos($cursor.X, $cursor.Y)
        "modo final: $(Campo 'modo'); panel visible: $((Panel).Visible); menu abierto: $([bool](Menu))"
        "TOTAL: $script:fallos fallo(s)"
    }
    'sin-motor' {
        # Stops the engine for a few seconds to see what the tray program shows, then starts it again.
        function Nombres {
            Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
            $AE = [System.Windows.Automation.AutomationElement]
            $barra = $AE::RootElement.FindFirst('Children', (New-Object System.Windows.Automation.PropertyCondition($AE::ClassNameProperty, 'Shell_TrayWnd')))
            foreach ($e in $barra.FindAll('Descendants', [System.Windows.Automation.Condition]::TrueCondition)) { $n = $e.Current.Name; if ($n -match 'Xeon|Procesador|Gr.fica') { "     barra: '$($n -replace '\s+', ' ')'" } }
        }
        $null = Abrir; $id = (Proc).Id
        try {
            Stop-Service XeonControl -WarningAction SilentlyContinue; Start-Sleep -Milliseconds 4500
            CapturaPanel 'ui-sinmotor.png'; Nombres
            [W]::Clic((Panel).H, 46, 527); Start-Sleep -Milliseconds 1500
            [W]::Clic((Panel).H, 131, 739); Start-Sleep -Milliseconds 1500
            P 'sin motor: pulsar un modo y la grafica no rompe el programa' ((Get-Process -Id $id -ErrorAction SilentlyContinue) -and (Panel).Visible) ''
        }
        finally { Start-Service XeonControl -WarningAction SilentlyContinue }
        Start-Sleep 7
        $m = Campo 'modo'; $g = Campo 'grafica'
        P 'el motor vuelve con el modo de antes (lo pulsado sin motor no se aplica a escondidas)' ((Campo 'control') -eq '1' -and $m -eq 'automatico' -and $g -eq 'sola') "modo $m, grafica $g"
        CapturaPanel 'ui-vuelve.png'; Nombres
        [W]::Tecla((Panel).H, 0x1B)
        "TOTAL: $script:fallos fallo(s)"
    }
    'reinicio' {
        # Restarts the engine -X times in Silencioso and checks that nobody changes the mode after it.
        $reg = 'C:\ProgramData\XeonControl\registro.txt'
        for ($i = 1; $i -le $X; $i++) {
            $n0 = @(Get-Content $reg).Count
            $null = Pedir 'modo silencioso'; Restart-Service XeonControl -WarningAction SilentlyContinue; Start-Sleep 9
            $m = Campo 'modo'; $lineas = @(Get-Content $reg | Select-Object -Skip $n0)
            P "vuelta ${i}: el modo sobrevive al reinicio y nadie lo cambia despues" ($m -eq 'silencioso' -and @($lineas | Where-Object { $_ -match 'Modo cambiado' }).Count -eq 1) "modo $m; el dueno lleva $([int]([W]::Inactivo() / 1000)) s sin tocar nada"
            $lineas | ForEach-Object { "     $($_.Substring(11))" }
        }
        $null = Pedir 'modo automatico'
        "TOTAL: $script:fallos fallo(s)"
    }
    'deja-normal' {
        # After tests that changed the mode through the pipe: makes Normal the remembered manual
        # mode again (the tray program only saves it when the mode is chosen in the panel) and
        # goes back to Automatic.
        if (-not (Panel).Visible) { $null = Abrir }
        [W]::Clic((Panel).H, 170, 527); Start-Sleep -Milliseconds 1200
        [W]::Clic((Panel).H, 304, 432); Start-Sleep -Milliseconds 1200
        [W]::Tecla((Panel).H, 0x1B)
        "modo $(Campo 'modo'); $((Get-Content "$env:APPDATA\XeonControl\ventana.txt") -join ' ')"
    }
    'persistencia' {
        # Flips the processor temperature switch, restarts the tray program, checks that the
        # choice was kept, and puts the switch back as it was.
        $pref = "$env:APPDATA\XeonControl\ventana.txt"
        function NIconos { @(Iconos | Where-Object { $_.Ancho -gt 100 }).Count }
        function AbreAjustes { if (-not (Panel).Visible) { $null = Abrir }; [W]::Clic((Panel).H, 317, 28); Start-Sleep -Milliseconds 700 }
        $antes = Get-Content $pref -Raw; "antes: $(($antes -split '\s+' | Where-Object { $_ -match 'tray' }) -join ' '), iconos $(NIconos)"
        $cpuAntes = $antes -match 'trayCpu=1'; $esperado = if ($cpuAntes) { 'trayCpu=0' } else { 'trayCpu=1' }
        AbreAjustes; [W]::Clic((Panel).H, 304, 112); Start-Sleep -Milliseconds 900
        $n1 = NIconos
        Get-Process XeonControl.Ventana | Stop-Process -Force; Start-Sleep 1; explorer.exe $exe; Start-Sleep 5
        P 'el interruptor cambiado se recuerda tras reiniciar el programa' ((Get-Content $pref -Raw) -match $esperado -and (NIconos) -eq $n1) "$esperado; iconos antes de reiniciar $n1, despues $(NIconos)"
        AbreAjustes; [W]::Clic((Panel).H, 304, 112); Start-Sleep -Milliseconds 900
        [W]::Clic((Panel).H, 56, 278); Start-Sleep -Milliseconds 300; [W]::Tecla((Panel).H, 0x1B)
        "despues: $(((Get-Content $pref -Raw) -split '\s+' | Where-Object { $_ -match 'tray' }) -join ' '), iconos $(NIconos)"
        "TOTAL: $script:fallos fallo(s)"
    }
    'luces' {
        # Opens the settings view and presses the lights switch twice. The lights go off for 3 s.
        if (-not (Panel).Visible) { $null = Abrir }
        [W]::Clic((Panel).H, 317, 28); Start-Sleep -Milliseconds 700
        $l0 = Campo 'luces'; P 'el motor dice que las luces estan encendidas' ($l0 -eq '1') "luces=$l0"
        [W]::Clic((Panel).H, 304, 222); Start-Sleep -Milliseconds 2500
        $l = Campo 'luces'; P 'interruptor de luces: apaga' ($l -eq '0') "luces=$l"
        CapturaPanel 'ui-luces-no.png'; Start-Sleep -Milliseconds 800
        [W]::Clic((Panel).H, 304, 222); Start-Sleep -Milliseconds 2500
        $l = Campo 'luces'; P 'interruptor de luces: enciende' ($l -eq '1') "luces=$l"
        CapturaPanel 'ui-luces-si.png'
        [W]::Clic((Panel).H, 56, 278); Start-Sleep -Milliseconds 400
        [W]::Tecla((Panel).H, 0x1B)
        "TOTAL: $script:fallos fallo(s)"
    }
    'fijo' {
        # Real mouse: tries to drag the panel by its header. -X -Y = centre of the main tray icon.
        $r = [System.Diagnostics.Stopwatch]::StartNew()
        while ([W]::Inactivo() -lt 3000 -and $r.ElapsedMilliseconds -lt 90000) { Start-Sleep -Milliseconds 200 }
        if ([W]::Inactivo() -lt 3000) { 'el dueno no deja de usar el PC: prueba real no hecha'; return }
        $cursor = New-Object W+PUNTO; [void][W]::GetCursorPos([ref]$cursor)
        if ((Panel).Visible) { [W]::Tecla((Panel).H, 0x1B); Start-Sleep -Milliseconds 400 }
        $ic = PosIcono 'Xeon Control'
        if (-not $ic) { 'no encuentro el icono en la barra: prueba no hecha'; return }
        [W]::ClicReal($ic[0], $ic[1], $false); Start-Sleep -Milliseconds 700; $a = Panel
        if (-not $a.Visible) { 'el panel no se abrio: prueba no hecha'; [void][W]::SetCursorPos($cursor.X, $cursor.Y); return }
        [W]::ArrastreReal($a.X + 100, $a.Y + 20, $a.X - 200, $a.Y - 150); Start-Sleep -Milliseconds 500; $b = Panel
        P 'arrastrar por la cabecera no mueve el panel' ($b.X -eq $a.X -and $b.Y -eq $a.Y -and $b.Ancho -eq $a.Ancho -and $b.Alto -eq $a.Alto) "antes $($a.X),$($a.Y); despues $($b.X),$($b.Y)"
        P 'sale en la esquina del reloj' ($b.X + $b.Ancho -ge $pantalla.Width - 30 -and $b.X + $b.Ancho -le $pantalla.Width) "borde derecho $($b.X + $b.Ancho), borde inferior $($b.Y + $b.Alto)"
        if ((Panel).Visible) { [W]::Tecla((Panel).H, 0x1B) }
        [void][W]::SetCursorPos($cursor.X, $cursor.Y)
        "TOTAL: $script:fallos fallo(s)"
    }
    'fugas' {
        $id = (Proc).Id; "inicio : $([W]::Recursos($id))"
        $ico = @(Iconos | Where-Object { $_.Ancho -gt 100 })[0]
        for ($i = 0; $i -lt 40; $i++) { [W]::Bandeja($ico.H, 0); Start-Sleep -Milliseconds 250 }
        "tras 40 aperturas y cierres: $([W]::Recursos($id))"
        Start-Sleep -Seconds $X
        "tras $X s mas con las temperaturas encendidas: $([W]::Recursos($id)); panel visible: $((Panel).Visible)"
    }
    'bandeja' {
        $ico = @(Iconos | Where-Object { $_.Ancho -gt 100 })[0]; "icono: $ico"
        if (-not (Panel).Visible) { [W]::Bandeja($ico.H, 0); Start-Sleep -Milliseconds 500 }
        P 'panel a la vista para empezar' (Panel).Visible ''
        [W]::Bandeja($ico.H, 0); Start-Sleep -Milliseconds 500
        P 'clic en el icono con el panel abierto lo esconde' (-not (Panel).Visible) ''
        [W]::Bandeja($ico.H, 0); Start-Sleep -Milliseconds 500
        $pa = Panel
        P 'clic en el icono con el panel escondido lo abre' $pa.Visible "$($pa.X),$($pa.Y)"
        P 'sale pegado a la esquina del reloj' ($pa.X + $pa.Ancho -le $pantalla.Width -and $pa.X + $pa.Ancho -ge $pantalla.Width - 30 -and $pa.Y + $pa.Alto -le $pantalla.Height - 40) "borde derecho $($pa.X + $pa.Ancho), borde inferior $($pa.Y + $pa.Alto)"
        [W]::Tecla($pa.H, 0x1B); Start-Sleep -Milliseconds 500
        P 'Esc lo esconde' (-not (Panel).Visible) ''
        for ($i = 0; $i -lt 6; $i++) { [W]::Bandeja($ico.H, 0); Start-Sleep -Milliseconds 120 }
        Start-Sleep -Milliseconds 500
        P 'seis clics rapidos no lo rompen (acaba escondido)' (-not (Panel).Visible -and (Proc)) ''
        [W]::Bandeja($ico.H, 0); Start-Sleep -Milliseconds 500
        [W]::Clic((Panel).H, $X, $Y); Start-Sleep -Milliseconds 700
        CapturaPanel 'ui-ajustes.png'
        "TOTAL: $script:fallos fallo(s)"
    }
}
