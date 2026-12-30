# Stream

Add-in unificado y open-source para **Autodesk Civil 3D (2025, 2026 y 2027)** y **Autodesk Revit (2025, 2026 y 2027)** con temas automáticos Autodesk Dark/Light e íconos vectoriales azul y naranja.

Convierte tus scripts de **Dynamo (`.dyn`)**, ensamblados **.NET (`.dll`)** (y en Civil 3D también **AutoLISP `.lsp`/`.vlx`**, **scripts `.scr`**) y comandos nativos en botones personalizables dentro de una pestaña propia del Ribbon (`Stream`), con perfiles por disciplina, paquetes `.stream`, sincronización de carpetas y ejecución dinámica de inputs de Dynamo.

## Arquitectura del monorepo

```text
Stream/
  src/
    Stream.Core/       # Modelos, config, .stream, logs, parser/patcher/preflight Dynamo, layout del Ribbon
    Stream.UI/         # Ventanas WPF (MVVM), temas Autodesk Dark/Light y galería de 32 íconos
    Stream.Civil3D/    # Host Civil 3D 2025–2027 (AutoCAD.NET + AcDynamoRuntime)
    Stream.Revit/      # Host Revit 2025–2027 (Nice3point.Revit.Api + DynamoRevitDS)
  tests/
    Stream.Core.Tests/ # Pruebas unitarias xUnit compartidas
  Bundle/              # Bundle Autoloader de Civil 3D (install.bat / package.bat)
  Installer/
    Civil3D/           # Instalador MSI per-user WiX v5 para Civil 3D 2025–2027
    Revit/             # Manifiesto .addin e instalador MSI per-user WiX v5 para Revit 2025–2027
```

## Compatibilidad

### Stream for Civil 3D (`.NET 10`)

| Serie AutoCAD | Civil 3D | Paquete `AutoCAD.NET` | Carpeta del bundle |
|---|---|---|---|
| `R25.0` | 2025 | 25.0.2 | `Contents\R25.0\Stream.dll` |
| `R25.1` | 2026 | 25.1.1 | `Contents\R25.1\Stream.dll` |
| `R26.0` | 2027 | 26.0.0 | `Contents\R26.0\Stream.dll` |

### Stream for Revit

| Revit | Target Framework | Paquete `Nice3point.Revit.Api.*` | Carpeta de instalación |
|---|---|---|---|
| 2025 | `net8.0-windows` | 2025.4.60 | `%APPDATA%\Autodesk\Revit\Addins\2025\Stream\` |
| 2026 | `net8.0-windows` | 2026.4.10 | `%APPDATA%\Autodesk\Revit\Addins\2026\Stream\` |
| 2027 | `net10.0-windows` | 2027.4.0 | `%APPDATA%\Autodesk\Revit\Addins\2027\Stream\` |

## Características principales

- **Pestaña Ribbon dinámica y en vivo**: botones grandes (`32×32`) y apilados compactos (`16×16`) agrupados automáticamente con `RibbonLayoutPlanner`.
- **Perfiles múltiples**: cambia de perfil directamente desde el menú desplegable del Ribbon.
- **Ejecución inteligente de Dynamo (`.dyn`)**:
  - `AutoDetectInputs` (por defecto): si el grafo no tiene nodos `IsInput`, se ejecuta en silencio. Si tiene inputs (`Slider`, `Number`, `String`, `Boolean`, `FilePath`, `DirectoryPath`, `Dropdown`, `Color`, `Select Object`, `Select Objects`, `Pick Point`), abre un diálogo WPF nativo con **pre-chequeo de motores Python y paquetes**, **validación de selecciones vacías**, **selector visual de color**, **filtros de búsqueda en listas largas (`>=10`)**, listas en vivo del documento activo y selección interactiva en el viewport.
  - Al finalizar muestra **`DynamoRunSummaryWindow`** con los **`Outputs` evaluados**, **warnings agrupados (`xN`)** y botón **Copy Report**.
  - `SilentRun`, `OpenInPlayer` y `OpenInDynamo`.
- **Soporte `.NET DLL` (`.dll`)**: carga ensamblados con `NETLOAD` + comando opcional en Civil 3D (o ejecuta directamente el comando si la DLL ya está cargada), y ejecuta clases `IExternalCommand` por nombre en Revit (autodetectada si solo hay una).
- **Soporte de comandos nativos**: comandos de AutoCAD/Civil 3D (más `.lsp`/`.vlx`/`.scr`) en Civil 3D, y `PostableCommand` / `RevitCommandId` en Revit.
- **Tema Autodesk Dark/Light automático**: sigue `COLORTHEME` en Civil 3D y `UIThemeManager.CurrentTheme` en Revit en tiempo real.
- **Galería de 33 íconos integrados** (incluyendo `.NET DLL` y 8 específicos para Revit: Muros, Vistas, Planos, Familias, Parámetros, MEP, Estructura y Habitaciones) + imágenes personalizadas.
- **Paquetes compartibles `.stream` (ZIP)** con campo `TargetHost` (`Civil3D` / `Revit`), scripts e íconos embebidos y aviso automático si importas un paquete pensado para otro host.
- **Atajos rápidos en el Ribbon**: `Shift + Click` abre el `.dyn` en Dynamo; `Ctrl + Click` abre su carpeta en el Explorador.

## Comandos de Civil 3D

| Comando | Alias | Descripción |
|---|---|---|
| `STREAM` | `STREAMMGR`, `STREAMCONFIG` | Abre el administrador WPF de Stream. |
| `STREAMADDSCRIPT` | `STREAMADDDYN` | Añade scripts `.dyn`/`.lsp`/`.vlx`/`.scr` al perfil activo. |
| `STREAMRELOAD` | — | Recarga `config.json`, sincroniza carpetas vinculadas y reconstruye el Ribbon. |
| `STREAMIMPORTFOLDER` | — | Importa los scripts de una carpeta como un nuevo panel. |
| `STREAMRUNDYN` / `STREAMOPENDYN` / `STREAMRUNINPUTS` | — | Despacho interno de ejecución silenciosa, apertura en editor y diálogo interactivo de Dynamo. |
| `STREAMINFO` / `STREAMLOGS` / `STREAMLOGFOLDER` | — | Diagnóstico y acceso a los logs activos. |

## Compilar e instalar

```powershell
# Regenerar íconos (opcional, ya incluidos en src/Stream.UI/Resources/Icons)
powershell -NoProfile -ExecutionPolicy Bypass -File tools\generate-icons.ps1

# Compilar y ejecutar pruebas
dotnet test Stream.slnx -c Release

# Compilar instalador MSI de Civil 3D (R25.0, R25.1, R26.0)
powershell -NoProfile -ExecutionPolicy Bypass -File Installer\Civil3D\build-msi.ps1

# Compilar instalador MSI y ZIP portable de Revit (2025, 2026, 2027)
powershell -NoProfile -ExecutionPolicy Bypass -File Installer\Revit\build-msi.ps1

# Instalación rápida de desarrollo en Revit 2026
Installer\Revit\install-revit.bat 2026

# Paquete portable de Civil 3D
Bundle\package.bat
```

- Ambos instaladores MSI son **por usuario** (sin permisos de administrador) y se desinstalan desde *Configuración → Aplicaciones*.

## Datos y logs (aislados por host)

| Host | Configuración / íconos / paquetes | Logs |
|---|---|---|
| Civil 3D | `%APPDATA%\Stream\` | `%LOCALAPPDATA%\Stream\logs\stream-YYYY-MM-DD.log` |
| Revit | `%APPDATA%\Stream\Revit\` | `%LOCALAPPDATA%\Stream\Revit\logs\stream-YYYY-MM-DD.log` |

*(Sobrescribibles con `STREAM_DATA_DIR` y `STREAM_LOG_DIR`.)*

## Licencia

Distribuido bajo la licencia [MIT](LICENSE).
