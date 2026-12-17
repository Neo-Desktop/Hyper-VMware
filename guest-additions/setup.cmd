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
echo Hyper-VMware Guest Additions
echo.
echo Windows PowerShell is not installed on this computer.
echo This is usual for Windows XP and Windows Server 2003.
echo.
echo Modern Hyper-V hosts do not support these systems. The last integration
echo services for them are on vmguest.iso from a Windows Server 2012 R2 host
echo (C:\Windows\System32\vmguest.iso). Attach that file and run setup.exe.
echo.
echo For more information, see README.TXT on this CD.
echo.
pause
exit /b 2
