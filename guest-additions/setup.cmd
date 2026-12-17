@echo off
rem Hyper-VMware Guest Additions: setup for Windows guests.
rem This file starts windows\install.ps1 with Windows PowerShell.
rem Usage: setup.cmd [/check]
rem   /check   Shows the status only. The script does not change the guest.

setlocal
set "GA_ROOT=%~dp0"
set "GA_MODE="
if /i "%~1"=="/check" set "GA_MODE=-CheckOnly"

where powershell.exe >nul 2>&1
if errorlevel 1 goto :nopowershell

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%GA_ROOT%windows\install.ps1" %GA_MODE%
set "GA_EXIT=%ERRORLEVEL%"
echo.
pause
exit /b %GA_EXIT%

:nopowershell
rem Windows XP and Windows Server 2003 usually do not have PowerShell.
rem Run the Microsoft integration services setup from the legacy folder, if the CD has it.
set "GA_ARCH=x86"
if /i "%PROCESSOR_ARCHITECTURE%"=="AMD64" set "GA_ARCH=amd64"
if /i "%PROCESSOR_ARCHITEW6432%"=="AMD64" set "GA_ARCH=amd64"
set "GA_LEGACY=%GA_ROOT%windows\legacy\support\%GA_ARCH%\setup.exe"
echo Hyper-VMware Guest Additions
echo.
if not exist "%GA_LEGACY%" goto :nolegacy
if defined GA_MODE goto :legacycheck
echo Starting the Microsoft integration services setup (%GA_ARCH%).
echo Windows restarts when it completes.
start "" /wait "%GA_LEGACY%"
set "GA_EXIT=%ERRORLEVEL%"
pause
exit /b %GA_EXIT%

:legacycheck
echo The integration services for this Windows version are on this CD (%GA_ARCH%).
echo Run setup.cmd without /check to install them.
echo.
pause
exit /b 0

:nolegacy
echo Windows PowerShell is not installed on this computer, and this CD does not
echo contain the integration services for older Windows versions.
echo.
echo The last integration services for Windows XP and Windows Server 2003 are on
echo vmguest.iso from a Windows Server 2012 R2 host
echo (C:\Windows\System32\vmguest.iso). Attach that file and run setup.exe.
echo.
echo For more information, see README.TXT on this CD.
echo.
pause
exit /b 2
