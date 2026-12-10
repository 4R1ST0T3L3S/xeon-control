<div align="center">

# Xeon Control

**Lightweight Windows service and system-tray UI for CPU/GPU fan curve regulation and PC case lighting in `.NET Framework 4.8`.**

[Español](README.md) · **English**

[![Build & Test](https://github.com/4R1ST0T3L3S/xeon-control/actions/workflows/ci.yml/badge.svg)](https://github.com/4R1ST0T3L3S/xeon-control/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/4R1ST0T3L3S/xeon-control)](https://github.com/4R1ST0T3L3S/xeon-control/releases/latest)
[![.NET Framework 4.8](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4)](https://dotnet.microsoft.com/)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

</div>

<p align="center">
  <img src="docs/media/desktop-en.png" alt="Xeon Control running on Windows 11 desktop" width="100%">
</p>

---

## Overview

**Xeon Control** replaces heavy third-party fan suites with a native Windows service (`XeonControl.Servicio`) paired with a minimal system-tray control panel (`XeonControl.Ventana`):

- **Smooth CPU thermal regulation:** reads per-core temperatures via `LibreHardwareMonitorLib` + `PawnIO`, filters brief spikes (3-sample sustained window with `1 °C` hysteresis), and limits fan slew rate (`+10 %/s` ramp-up, `-1 %/s` ramp-down).
- **6 fan profiles:** automatic mode plus 5 manual linear-ramp modes.
- **Independent GPU fan override:** keep GPU fans on automatic control (`sola`) or pin them to `60 %`, `80 %`, or `100 %`.
- **Automatic fail-safes:** forces `100 %` immediately if CPU reaches `76 °C` or GPU reaches `84 °C`, and hands control back to the motherboard/GPU after `3` invalid readings or `30 s` without a valid sensor (as well as cleanly on shutdown).
- **System-tray temperature icons:** live CPU and GPU temperature icons next to the Windows clock (CPU: `< 65 °C` white, `65–74 °C` amber, `>= 75 °C` red; GPU: `< 69 °C`, `69–78 °C`, `>= 79 °C`).
- **Direct Corsair USB HID lighting control:** toggles both channels on a Corsair Lighting Node Pro (`0x1B1C:0x0C0B`) without background vendor software.

---

## Screenshots

<p align="center">
  <img src="docs/media/panels-en.png" alt="Panel states and taskbar temperature icons" width="100%">
</p>

<details>
<summary>View individual raw screenshots</summary>

| Idle (`Automatic`) | Under Load (`Normal` + GPU `80 %`) | Settings | Tray Icons |
| :---: | :---: | :---: | :---: |
| <img src="docs/capturas/reposo.png" alt="Idle panel" width="210"> | <img src="docs/capturas/render.png" alt="Panel under load" width="210"> | <img src="docs/capturas/ajustes.png" alt="Settings panel" width="210"> | <img src="docs/capturas/temperaturas.png" alt="Tray temperature icons" width="210"> |

</details>

---

## Fan Modes & Curves

Each mode defines a flat minimum speed up to a base temperature, a linear ramp, and a flat maximum above the upper threshold:

| Mode (`key`) | Min | Up to temp | Max | Full at | Intended use |
| --- | ---: | ---: | ---: | ---: | --- |
| **Automático** (`automatico`) | `15 %` | `52 °C` | `100 %` | `72 °C` | Balanced daily automatic control |
| **Noche** (`noche`) | `10 %` | `62 °C` | `70 %` | `74 °C` | Minimum noise |
| **Silencioso** (`silencioso`) | `15 %` | `55 °C` | `80 %` | `72 °C` | Light work or media playback |
| **Normal** (`normal`) | `45 %` | `62 °C` | `100 %` | `72 °C` | Steady 45 % baseline |
| **Rendimiento** (`rendimiento`) | `60 %` | `55 °C` | `100 %` | `68 °C` | Rendering and heavy workloads |
| **Turbo** (`turbo`) | `100 %` | `0 °C` | `100 %` | `100 °C` | Constant 100 % airflow |

---

## Architecture

```mermaid
flowchart LR
    UI["XeonControl.Ventana<br/>(WinForms + System Tray)"] <-->|Named Pipe: XeonControl| SVC["XeonControl.Servicio<br/>(Windows Service / CLI)"]
    SVC --> CORE["XeonControl.Nucleo<br/>(Engine, Regulator, Modes)"]
    SVC --> LHM["LibreHardwareMonitorLib<br/>+ PawnIO (CPU/Board/GPU)"]
    SVC --> HID["HidSharp<br/>(Corsair USB HID)"]
    PROBE["Sonda.exe<br/>(Hardware sensor probe)"] --> LHM
```

### Repository Layout

```text
├── src/
│   ├── nucleo/          # Engine, regulator, modes, atomic settings, and named-pipe IPC
│   ├── servicio/        # Windows service host, hardware adapter, and Corsair USB HID lights
│   ├── ventana/         # WinForms tray application and live temperature icons
│   └── sonda/           # CLI tool to inspect sensors and run thermal step tests
├── tests/
│   ├── nucleo.pruebas/  # 133 unit tests (xUnit)
│   ├── pruebas-en-vivo/ # PowerShell live verification scripts
│   └── datos/           # Thermal curve CSV samples
├── docs/
│   ├── AUDITORIA-CODEX.md
│   ├── diseno/          # UI design mockups
│   └── capturas/        # Application screenshots
├── XeonControl.sln
├── actualizar.ps1       # Builds Release and updates C:\Program Files\XeonControl with rollback
└── nuget.config
```

---

## Download & Installation

### 1. Download compiled binaries

Download **`XeonControl-v1.0.0-win-x64.zip`** from [Releases](https://github.com/4R1ST0T3L3S/xeon-control/releases/latest) and extract it to `C:\Program Files\XeonControl`.

> **Requirements:** Windows 10/11 x64, `.NET Framework 4.8`, Administrator privileges, and the **PawnIO** driver for motherboard/CPU sensor access.

### 2. Register the Windows service and launch the tray app

From an elevated PowerShell prompt:

```powershell
sc.exe create XeonControl binPath= "`"C:\Program Files\XeonControl\XeonControl.Servicio.exe`"" start= auto
sc.exe start XeonControl
Start-Process "C:\Program Files\XeonControl\XeonControl.Ventana.exe"
```

### 3. CLI usage

```powershell
# Run the engine interactively in console mode
XeonControl.Servicio.exe consola [seconds]

# Read-only monitoring without touching fan controls
XeonControl.Servicio.exe mirar [seconds]

# Query or send commands over the named pipe
XeonControl.Servicio.exe pedir estado
XeonControl.Servicio.exe pedir "modo silencioso"
XeonControl.Servicio.exe pedir "grafica 80"
XeonControl.Servicio.exe pedir "luces si"

# Toggle Corsair case lights directly over USB HID
XeonControl.Servicio.exe luces <si|no>

# List hardware sensor IDs on your machine
Sonda.exe
```

> **Hardware note:** sensor IDs in [`src/servicio/EquipoReal.cs`](src/servicio/EquipoReal.cs) target an `nct6779d` Super I/O chip (`/lpc/nct6779d/0/...`), Intel CPU (`/intelcpu/0/load/0`), and NVIDIA GPU (`/gpu-nvidia/0/...`). Run `Sonda.exe` as Administrator to inspect your motherboard's exact sensor paths before compiling for different hardware.

---

## Build from Source

```powershell
dotnet build XeonControl.sln -c Release
dotnet test XeonControl.sln
```

To update the local `C:\Program Files\XeonControl` installation with automatic backup and rollback on failure:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\actualizar.ps1
```

---

## License

Released under the [MIT License](LICENSE).
