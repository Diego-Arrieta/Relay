@echo off
setlocal
set DEST=%APPDATA%\Autodesk\ApplicationPlugins\Stream.bundle

if not exist "%DEST%" (
    echo Nothing to remove: "%DEST%" does not exist.
    exit /b 0
)

rmdir /s /q "%DEST%"
echo Removed "%DEST%".
