@echo off
setlocal
set REPO=%~dp0..
set DEST=%APPDATA%\Autodesk\ApplicationPlugins\Stream.bundle

tasklist /fi "imagename eq acad.exe" /nh 2>nul | find /i "acad.exe" >nul
if not errorlevel 1 (
    echo WARNING: AutoCAD / Civil 3D is running.
    echo Close it before reinstalling: the installed DLL cannot be replaced while loaded.
    echo.
)

echo [1/3] Building Stream for Civil 3D (Release) for Civil 3D 2025, 2026 and 2027...
for %%S in (R25.0 R25.1 R26.0) do (
    dotnet build "%REPO%\src\Stream.Civil3D\Stream.Civil3D.csproj" -c Release -p:AcadSeries=%%S --nologo
    if errorlevel 1 goto :error
)

echo [2/3] Copying bundle manifest to %DEST% ...
if not exist "%DEST%\Contents" mkdir "%DEST%\Contents"
copy /y "%~dp0Stream.bundle\PackageContents.xml" "%DEST%\" >nul
if errorlevel 1 goto :error

echo [3/3] Copying Stream.dll and dependencies per Civil 3D series...
for %%S in (R25.0 R25.1 R26.0) do (
    if not exist "%DEST%\Contents\%%S" mkdir "%DEST%\Contents\%%S"
    if errorlevel 1 goto :error
    copy /y "%REPO%\src\Stream.Civil3D\bin\%%S\Release\net10.0-windows\*.dll" "%DEST%\Contents\%%S\" >nul
    if errorlevel 1 goto :error
    copy /y "%REPO%\src\Stream.Civil3D\bin\%%S\Release\net10.0-windows\Stream.deps.json" "%DEST%\Contents\%%S\" >nul
    if errorlevel 1 goto :error
)

echo.
echo Done. Start Civil 3D 2025, 2026 or 2027; the "Stream" ribbon tab is created automatically.
exit /b 0

:error
echo.
echo FAILED. Check the messages above.
exit /b 1
