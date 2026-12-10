<div align="center">

# Xeon Control

**Servicio de Windows e interfaz en la bandeja del sistema para el control térmico de ventiladores (CPU/GPU) e iluminación de caja en `.NET Framework 4.8`.**

**Español** · [English](README.en.md)

[![Build & Test](https://github.com/4R1ST0T3L3S/xeon-control/actions/workflows/ci.yml/badge.svg)](https://github.com/4R1ST0T3L3S/xeon-control/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/4R1ST0T3L3S/xeon-control)](https://github.com/4R1ST0T3L3S/xeon-control/releases/latest)
[![.NET Framework 4.8](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4)](https://dotnet.microsoft.com/)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

</div>

<p align="center">
  <img src="docs/media/desktop-es.png" alt="Xeon Control funcionando en escritorio Windows 11" width="100%">
</p>

---

## ¿Para qué sirve?

**Xeon Control** sustituye soluciones genéricas pesadas por un servicio nativo de Windows ligero (`XeonControl.Servicio`) acompañado de un panel minimalista en la bandeja del sistema (`XeonControl.Ventana`):

- **Regulación térmica de CPU sin saltos bruscos:** lee la temperatura de cada núcleo mediante `LibreHardwareMonitorLib` + `PawnIO`, filtra picos breves (ventana de 3 lecturas sostenidas con histéresis de `1 °C`) y limita la rampa de ventiladores (`+10 %/s` al subir, `-1 %/s` al bajar).
- **6 perfiles de ventilación:** modo automático y 5 modos manuales con curva lineal propia.
- **Control independiente de GPU:** deja la gráfica en modo automático (`sola`) o fija sus ventiladores al `60 %`, `80 %` o `100 %`.
- **Protecciones de seguridad automáticas:** fuerza el `100 %` inmediato si la CPU alcanza `76 °C` o la GPU `84 °C`, y devuelve el control a la placa base o gráfica tras `3` lecturas inválidas o `30 s` sin sensor válido (y siempre al detener el servicio).
- **Monitorización en la bandeja del sistema:** iconos dinámicos con la temperatura en tiempo real de CPU y GPU junto al reloj de Windows (CPU: `< 65 °C` blanco, `65–74 °C` ámbar, `>= 75 °C` rojo; GPU: `< 69 °C`, `69–78 °C`, `>= 79 °C`).
- **Control de iluminación Corsair por USB HID:** enciende o apaga ambos canales de un controlador Corsair Lighting Node Pro (`0x1B1C:0x0C0B`) sin software de terceros en segundo plano.

---

## Capturas de pantalla

<p align="center">
  <img src="docs/media/panels-es.png" alt="Estados del panel e iconos de temperatura en bandeja" width="100%">
</p>

<details>
<summary>Ver capturas individuales originales</summary>

| Reposo (`Automático`) | Carga (`Normal` + GPU `80 %`) | Ajustes | Iconos en bandeja |
| :---: | :---: | :---: | :---: |
| <img src="docs/capturas/reposo.png" alt="Panel en reposo" width="210"> | <img src="docs/capturas/render.png" alt="Panel bajo carga" width="210"> | <img src="docs/capturas/ajustes.png" alt="Panel de ajustes" width="210"> | <img src="docs/capturas/temperaturas.png" alt="Iconos de temperatura en bandeja" width="210"> |

</details>

---

## Modos y curvas de ventilación

Cada modo define un porcentaje mínimo plano hasta una temperatura base, una rampa lineal intermedia y un máximo plano a partir de la temperatura límite:

| Modo (`clave`) | Mínimo | Hasta temp. | Máximo | A partir de | Uso previsto |
| --- | ---: | ---: | ---: | ---: | --- |
| **Automático** (`automatico`) | `15 %` | `52 °C` | `100 %` | `72 °C` | Regulación diaria equilibrada |
| **Noche** (`noche`) | `10 %` | `62 °C` | `70 %` | `74 °C` | Mínimo ruido |
| **Silencioso** (`silencioso`) | `15 %` | `55 °C` | `80 %` | `72 °C` | Trabajo ligero o vídeo |
| **Normal** (`normal`) | `45 %` | `62 °C` | `100 %` | `72 °C` | Base constante al 45 % |
| **Rendimiento** (`rendimiento`) | `60 %` | `55 °C` | `100 %` | `68 °C` | Renders y carga sostenida |
| **Turbo** (`turbo`) | `100 %` | `0 °C` | `100 %` | `100 °C` | Ventiladores siempre al 100 % |

---

## Arquitectura

```mermaid
flowchart LR
    UI["XeonControl.Ventana<br/>(WinForms + Bandeja)"] <-->|Named Pipe: XeonControl| SVC["XeonControl.Servicio<br/>(Windows Service / CLI)"]
    SVC --> CORE["XeonControl.Nucleo<br/>(Motor, Regulador, Modos)"]
    SVC --> LHM["LibreHardwareMonitorLib<br/>+ PawnIO (CPU/Placa/GPU)"]
    SVC --> HID["HidSharp<br/>(Corsair USB HID)"]
    PROBE["Sonda.exe<br/>(Diagnóstico sensores)"] --> LHM
```

### Estructura del repositorio

```text
├── src/
│   ├── nucleo/          # Motor, regulador, modos, ajustes atómicos y servidor/cliente IPC
│   ├── servicio/        # Host de servicio de Windows, adaptador de hardware y luces Corsair
│   ├── ventana/         # Interfaz gráfica WinForms e iconos de temperatura en bandeja
│   └── sonda/           # Herramienta CLI para listar sensores y ejecutar pruebas térmicas
├── tests/
│   ├── nucleo.pruebas/  # 133 pruebas unitarias (xUnit)
│   ├── pruebas-en-vivo/ # Scripts PowerShell para verificar el servicio e interfaz en vivo
│   └── datos/           # Muestras CSV de curvas térmicas
├── docs/
│   ├── AUDITORIA-CODEX.md
│   ├── diseno/          # Bocetos de diseño de la interfaz
│   └── capturas/        # Capturas de la aplicación
├── XeonControl.sln
├── actualizar.ps1       # Compila en Release y actualiza C:\Program Files\XeonControl con rollback
└── nuget.config
```

---

## Descarga e instalación del ejecutable

### 1. Descargar binarios compilados

Descarga el paquete **`XeonControl-v1.0.0-win-x64.zip`** desde [Releases](https://github.com/4R1ST0T3L3S/xeon-control/releases/latest) y extráelo en `C:\Program Files\XeonControl`.

> **Requisitos:** Windows 10/11 x64, `.NET Framework 4.8`, permisos de administrador y controlador **PawnIO** para acceder a los sensores de placa/CPU.

### 2. Registrar el servicio e iniciar la bandeja

En una terminal PowerShell **como administrador**:

```powershell
sc.exe create XeonControl binPath= "`"C:\Program Files\XeonControl\XeonControl.Servicio.exe`"" start= auto
sc.exe start XeonControl
Start-Process "C:\Program Files\XeonControl\XeonControl.Ventana.exe"
```

### 3. Uso por línea de comandos

```powershell
# Ejecutar el motor en consola (útil para depurar)
XeonControl.Servicio.exe consola [segundos]

# Ejecutar solo lectura sin escribir en ventiladores
XeonControl.Servicio.exe mirar [segundos]

# Consultar o cambiar estado por tubería con nombre
XeonControl.Servicio.exe pedir estado
XeonControl.Servicio.exe pedir "modo silencioso"
XeonControl.Servicio.exe pedir "grafica 80"
XeonControl.Servicio.exe pedir "luces si"

# Encender/apagar luces Corsair directamente por USB HID
XeonControl.Servicio.exe luces <si|no>

# Listar identificadores de sensores de hardware en tu equipo
Sonda.exe
```

> **Nota de hardware:** los identificadores de sensores en [`src/servicio/EquipoReal.cs`](src/servicio/EquipoReal.cs) están configurados para una placa con chip `nct6779d` (`/lpc/nct6779d/0/...`), CPU Intel (`/intelcpu/0/load/0`) y GPU NVIDIA (`/gpu-nvidia/0/...`). Ejecuta `Sonda.exe` como administrador para consultar los identificadores exactos de tu placa base antes de compilar si usas otro hardware.

---

## Compilación desde el código fuente

```powershell
dotnet build XeonControl.sln -c Release
dotnet test XeonControl.sln
```

Para desplegar cambios sobre la instalación local de `C:\Program Files\XeonControl` con copia previa y reversión automática ante fallos:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\actualizar.ps1
```

---

## Licencia

Distribuido bajo licencia [MIT](LICENSE).
