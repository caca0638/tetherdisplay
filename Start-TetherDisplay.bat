@echo off
if not exist "%~dp0TetherDisplay.exe" (
    echo Building TetherDisplay.exe from source...
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1"
    if errorlevel 1 exit /b %errorlevel%
)
start "" "%~dp0TetherDisplay.exe"
