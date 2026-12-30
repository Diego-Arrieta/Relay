# Stream

Add-in para **Civil 3D 2025, 2026 y 2027 (.NET 10)** con temas automáticos Autodesk Dark/Light e íconos vectoriales azul y naranja.

Un mismo instalador incluye el binario compilado para cada serie de Civil 3D (el Autoloader carga el que corresponde al host):

| Serie AutoCAD | Civil 3D | Paquete `AutoCAD.NET` | Carpeta del bundle |
|---|---|---|---|
| `R25.0` | 2025 | 25.0.2 | `Contents\R25.0\Stream.dll` |
| `R25.1` | 2026 | 25.1.1 | `Contents\R25.1\Stream.dll` |
| `R26.0` | 2027 | 26.0.0 | `Contents\R26.0\Stream.dll` |

Convierte tus scripts de **Dynamo (`.dyn`)**, **AutoLISP (`.lsp`/`.vlx`)**, **scripts (`.scr`)** y **comandos de AutoCAD/Civil 3D** en botones personalizables dentro de una pestaña propia del Ribbon (`Stream`), con perfiles, paquetes `.stream`, sincronización de carpetas y ejecución dinámica de inputs de Dynamo.

## Características principales

- **Pestaña Ribbon dinámica y en vivo**: botones grandes (`32×32`) y apilados compactos (`16×16`) agrupados en 2–3 filas en pilas balanceadas automáticamente.
- **Perfiles múltiples**: cambia de perfil (ej. *Default*, *Vial*, *Drenaje*, *QA*) directamente desde el menú desplegable del Ribbon.
- **Ejecución inteligente de Dynamo (`.dyn`)**:
  - `AutoDetectInputs` (por defecto): si el grafo no tiene nodos `IsInput`, se ejecuta en silencio con `AcDynamoRuntime.RunDynamoScript` (con fallback a la cola de comandos). Si tiene inputs (`Slider`, `Number`, `String`, `Boolean`, `FilePath`, `DirectoryPath`, `Dropdown`, `CustomSelection`, `Enum*`, `Color`, **`Select Object`**, **`Select Objects`**, **`Pick Point`**), muestra un diálogo WPF integrado con **pre-chequeo de motores Python y paquetes**, **validación de selecciones vacías**, **selector visual de color**, **filtros de búsqueda en listas largas (`>=10` elementos)**, listas en vivo del dibujo activo y selección interactiva directa en el viewport de Civil 3D. Al finalizar muestra una ventana resumen con los **`Outputs`** evaluados, **warnings agrupados** (`xN`) y botón **Copy Report**. Si existen nodos personalizados de terceros no mapeados, ofrece abrir **Dynamo Player**.
  - `SilentRun`, `OpenInPlayer` y `OpenInDynamo`.
- **Soporte multi-script**: además de `.dyn`, admite AutoLISP (`.lsp`/`.vlx`, con comando de entrada opcional), AutoCAD scripts (`.scr`) y comandos directos de Civil 3D.
- **Tema Autodesk Dark/Light automático**: sigue la variable de sistema `COLORTHEME` de Civil 3D en tiempo real.
- **Galería de íconos integrada**: 24 íconos vectoriales/PNG en azul y naranja + soporte para imágenes personalizadas (`.png`, `.jpg`, `.ico`).
- **Paquetes compartibles `.stream` (ZIP)**: exporta un perfil con sus scripts e íconos embebidos (con opción *Read-Only*) para distribuirlo al equipo.
- **Añadir scripts rápidamente**: agrega uno o varios archivos `.dyn` (o `.lsp`/`.vlx`/`.scr`) con multiselección, arrastrar y soltar (*drag & drop*) sobre el manager, el botón **Add Script** del Ribbon o el comando `STREAMADDSCRIPT`.
- **Sincronización de carpetas**: vincula una carpeta a un panel para importar scripts nuevos automáticamente con `Sync Now` o `STREAMRELOAD`.
- **Atajos rápidos en el Ribbon**:
  - **`Shift + Click`**: abre el archivo `.dyn` directamente en el editor de **Dynamo** (o abre el archivo `.lsp`/`.vlx`/`.scr` en el editor predeterminado del sistema).
  - **`Ctrl + Click`**: abre la carpeta del script en el **Explorador de Windows** seleccionando el archivo.

## Comandos

| Comando | Alias | Descripción |
|---|---|---|
| `STREAM` | `STREAMMGR`, `STREAMCONFIG` | Abre el administrador WPF de Stream (perfiles, paneles, botones, vista previa e íconos). |
| `STREAMADDSCRIPT` | `STREAMADDDYN` | Añade uno o varios scripts `.dyn` (o `.lsp`/`.vlx`/`.scr`) directamente al perfil activo y reconstruye el Ribbon. |
| `STREAMRELOAD` | — | Recarga `config.json`, sincroniza carpetas vinculadas y reconstruye la pestaña del Ribbon. |
| `STREAMIMPORTFOLDER` | — | Importa los scripts de una carpeta como un nuevo panel en el perfil activo. |
| `STREAMRUNDYN` | — | Ejecuta la siguiente ejecución de Dynamo pendiente en la cola (`DynamoRunRequestQueue`) usando la API `AcDynamoRuntime`; lo usan internamente los botones de Dynamo. |
| `STREAMOPENDYN` | — | Abre el archivo `.dyn` pendiente (`DynamoOpenRequestQueue`) directamente en el editor de Dynamo; se usa con `Shift + Click` o modo `OpenInDynamo`. |
| `STREAMRUNINPUTS` | — | Abre el diálogo interactivo de inputs de Dynamo (`DynamoInteractiveRunQueue`) en contexto de comando para habilitar selección directa en el viewport y listas en vivo del DWG. |
| `STREAMINFO` | — | Muestra versión/serie compilada, versión del host, ruta de la DLL, perfil activo, estado del Ribbon, config y log activo. |
| `STREAMLOGS` | — | Muestra los últimos errores de hoy y abre el archivo de log activo. |
| `STREAMLOGFOLDER` | — | Abre `%LOCALAPPDATA%\Stream\logs\` en el Explorador. |

## Compilar e instalar

```powershell
# Generar íconos (opcional, ya incluidos en Resources/Icons)
powershell -NoProfile -ExecutionPolicy Bypass -File tools\generate-icons.ps1

# Compilar y ejecutar pruebas (sabor por defecto: R25.1 / Civil 3D 2026)
dotnet build Stream.slnx -c Release
dotnet test Stream.slnx

# Compilar un sabor concreto (R25.0 = 2025, R25.1 = 2026, R26.0 = 2027)
dotnet build Stream\Stream.csproj -c Release -p:AcadSeries=R25.0

# Generar el instalador MSI multi-versión (requiere WiX Toolset v5: dotnet tool install --global wix --version 5.0.2)
powershell -NoProfile -ExecutionPolicy Bypass -File Installer\build-msi.ps1
```

- **Instalador MSI** (recomendado): descargar `Stream-Setup-<versión>.msi` desde [Releases](https://github.com/Diego-Arrieta/Stream/releases) y ejecutarlo. Instala `Stream.bundle` (con los binarios de 2025, 2026 y 2027) en `%APPDATA%\Autodesk\ApplicationPlugins\` **por usuario** (sin permisos de administrador; cerrar Civil 3D antes de instalar o actualizar). Se desinstala desde *Configuración → Aplicaciones*.
- **Desarrollo**: `NETLOAD` → `Stream\bin\<serie>\Release\net10.0-windows\Stream.dll`, por ejemplo `Stream\bin\R25.1\Release\net10.0-windows\Stream.dll` para Civil 3D 2026.
- La serie activa se elige con `-p:AcadSeries=R25.0|R25.1|R26.0` (ver `Directory.Build.props`; por defecto `R25.1`). Cada sabor usa su propio `obj/<serie>/` y `bin/<serie>/` y se compila contra el paquete `AutoCAD.NET` correspondiente. `STREAMINFO` informa la serie compilada y la versión del host.
- **Instalación manual**: ejecutar `Bundle\install.bat` (copia `Stream.bundle` a `%APPDATA%\Autodesk\ApplicationPlugins\`).
- **Paquete portable**: `Bundle\package.bat` genera `dist\Stream.zip` con el bundle listo para descomprimir en `%APPDATA%\Autodesk\ApplicationPlugins\`.

## Datos y logs

- **Configuración**: `%APPDATA%\Stream\config.json` (con respaldo automático `.bak` y sobrescribible con `STREAM_DATA_DIR`).
- **Íconos personalizados**: `%APPDATA%\Stream\icons\`.
- **Paquetes importados**: `%APPDATA%\Stream\packages\`.
- **Logs**: `%LOCALAPPDATA%\Stream\logs\stream-YYYY-MM-DD.log` (sobrescribible con `STREAM_LOG_DIR`).

## Licencia

Distribuido bajo la licencia [MIT](LICENSE).
