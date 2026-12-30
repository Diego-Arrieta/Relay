@echo off
setlocal
set REPO=%~dp0..
set STAGE=%REPO%\dist
set BUNDLE=%STAGE%\Stream.bundle
set ZIP=%STAGE%\Stream-Civil3D.zip

echo [1/3] Building Stream for Civil 3D (Release) for Civil 3D 2025, 2026 and 2027...
for %%S in (R25.0 R25.1 R26.0) do (
    dotnet build "%REPO%\src\Stream.Civil3D\Stream.Civil3D.csproj" -c Release -p:AcadSeries=%%S --nologo
    if errorlevel 1 goto :error
)

echo [2/3] Staging the bundle in %BUNDLE% ...
if exist "%BUNDLE%" rmdir /s /q "%BUNDLE%"
mkdir "%BUNDLE%\Contents"
if errorlevel 1 goto :error
copy /y "%~dp0Stream.bundle\PackageContents.xml" "%BUNDLE%\" >nul
if errorlevel 1 goto :error
for %%S in (R25.0 R25.1 R26.0) do (
    mkdir "%BUNDLE%\Contents\%%S"
    if errorlevel 1 goto :error
    copy /y "%REPO%\src\Stream.Civil3D\bin\%%S\Release\net10.0-windows\*.dll" "%BUNDLE%\Contents\%%S\" >nul
    if errorlevel 1 goto :error
    copy /y "%REPO%\src\Stream.Civil3D\bin\%%S\Release\net10.0-windows\Stream.deps.json" "%BUNDLE%\Contents\%%S\" >nul
    if errorlevel 1 goto :error
)

echo [3/3] Zipping to %ZIP% ...
if exist "%ZIP%" del /q "%ZIP%"
powershell -NoProfile -ExecutionPolicy Bypass -Command "Compress-Archive -Path '%BUNDLE%' -DestinationPath '%ZIP%'"
if errorlevel 1 goto :error

echo.
echo Shareable package: %ZIP%
echo The receiver unzips it into %%APPDATA%%\Autodesk\ApplicationPlugins\
exit /b 0

:error
echo.
echo FAILED. Check the messages above.
exit /b 1
