@echo off
setlocal
set REPO=%~dp0..\..
set TARGET=%1
if "%TARGET%"=="" set TARGET=2026

tasklist /fi "imagename eq Revit.exe" /nh 2>nul | find /i "Revit.exe" >nul
if not errorlevel 1 (
    echo WARNING: Autodesk Revit is running.
    echo Close Revit before reinstalling: the loaded DLL cannot be replaced.
    echo.
)

if "%TARGET%"=="2027" (
    set TFM=net10.0-windows
) else (
    set TFM=net8.0-windows
)

echo [1/3] Building Stream.Revit (Release) for Revit %TARGET% (%TFM%)...
dotnet build "%REPO%\src\Stream.Revit\Stream.Revit.csproj" -c Release -p:RevitVersion=%TARGET% --nologo
if errorlevel 1 goto :error

set DEST=%APPDATA%\Autodesk\Revit\Addins\%TARGET%
echo [2/3] Copying Stream.addin to %DEST% ...
if not exist "%DEST%\Stream" mkdir "%DEST%\Stream"
copy /y "%~dp0Stream.addin" "%DEST%\" >nul
if errorlevel 1 goto :error

echo [3/3] Copying Stream.Revit.dll and dependencies...
copy /y "%REPO%\src\Stream.Revit\bin\%TARGET%\Release\%TFM%\*.dll" "%DEST%\Stream\" >nul
if errorlevel 1 goto :error
copy /y "%REPO%\src\Stream.Revit\bin\%TARGET%\Release\%TFM%\Stream.Revit.deps.json" "%DEST%\Stream\" >nul
if errorlevel 1 goto :error

echo.
echo Done. Start Revit %TARGET%; the "Stream" ribbon tab is created automatically.
exit /b 0

:error
echo.
echo FAILED. Check the messages above.
exit /b 1
