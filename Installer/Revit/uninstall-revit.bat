@echo off
setlocal
for %%V in (2025 2026 2027) do (
    set DEST=%APPDATA%\Autodesk\Revit\Addins\%%V
    if exist "%APPDATA%\Autodesk\Revit\Addins\%%V\Stream.addin" (
        del /q "%APPDATA%\Autodesk\Revit\Addins\%%V\Stream.addin"
        echo Removed Stream.addin from Revit %%V
    )
    if exist "%APPDATA%\Autodesk\Revit\Addins\%%V\Stream" (
        rmdir /s /q "%APPDATA%\Autodesk\Revit\Addins\%%V\Stream"
        echo Removed Stream folder from Revit %%V
    )
)
echo Done.
