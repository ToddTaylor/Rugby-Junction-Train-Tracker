@echo off
rem Runs Install.ps1 from this folder as administrator. PowerShell's script
rem execution policy is bypassed for this run only; the computer's policy is
rem not changed. Double-click this file, or run it with Install.ps1 options,
rem for example: Install.cmd -User "Rugby Junction"
setlocal
cd /d "%~dp0"

net session >nul 2>&1
if errorlevel 1 (
    echo Requesting administrator rights...
    if "%~1"=="" (
        powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    ) else (
        powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath '%~f0' -ArgumentList '%*' -Verb RunAs"
    )
    exit /b
)

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install.ps1" %*
set RC=%ERRORLEVEL%
echo.
if %RC% neq 0 (echo Installation failed.) else (echo Installation finished.)
pause
exit /b %RC%
