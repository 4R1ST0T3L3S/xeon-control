# Xeon Control

Servicio de Windows y aplicación de bandeja del sistema para controlar ventiladores (CPU/GPU) e iluminación Corsair en `.NET Framework 4.8`.

## Estructura

```text
├── src/
│   ├── nucleo/          # Lógica de regulación, curvas, ajustes y tubería con nombre (IPC)
│   ├── servicio/        # Servicio de Windows y adaptador de hardware (LibreHardwareMonitor + PawnIO)
│   ├── ventana/         # Interfaz WinForms e icono en la bandeja del sistema
│   └── sonda/           # Utilidad CLI de sondeo de sensores y prueba térmica por pasos
├── tests/
│   ├── nucleo.pruebas/  # Pruebas unitarias (xUnit)
│   ├── pruebas-en-vivo/ # Scripts PowerShell de verificación sobre el servicio instalado
│   └── datos/           # Registros CSV de curvas térmicas
├── docs/
│   ├── AUDITORIA-CODEX.md
│   ├── diseno/          # Bocetos de la interfaz
│   └── capturas/        # Capturas de la aplicación en ejecución
├── XeonControl.sln
├── actualizar.ps1       # Compila en Release y actualiza C:\Program Files\XeonControl con rollback
└── nuget.config
```

## Requisitos

- Windows 10/11 x64 con `.NET Framework 4.8`
- `.NET SDK` (en este equipo: `%LOCALAPPDATA%\dotnet-sdk\dotnet.exe`)

## Compilación y pruebas

```powershell
# Compilar toda la solución en Release
dotnet build XeonControl.sln -c Release

# Ejecutar pruebas unitarias
dotnet test XeonControl.sln
```

## Despliegue local

Desde una PowerShell con permisos de administrador:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\actualizar.ps1
```

Compila los proyectos en `Release`, detiene el servicio `XeonControl` y la ventana, realiza copia previa en `C:\Program Files\XeonControl.anterior`, instala los nuevos binarios y verifica la salud por tubería con nombre. Si falla, restaura la versión anterior automáticamente.
