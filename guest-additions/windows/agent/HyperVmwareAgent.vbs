' Starts the Hyper-VMware agent (HyperVmwareAgent.ps1) without a console window.
' The scheduled task and the Send To menu use this file. All arguments go to the script.
Option Explicit
Dim shell, folder, command, argument
Set shell = CreateObject("WScript.Shell")
folder = CreateObject("Scripting.FileSystemObject").GetParentFolderName(WScript.ScriptFullName)
command = "powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File """ & folder & "\HyperVmwareAgent.ps1"""
For Each argument In WScript.Arguments
    command = command & " """ & argument & """"
Next
shell.Run command, 0, False
