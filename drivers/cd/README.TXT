Hyper-VMware guest drivers disc (test build)
============================================

These drivers are phase 0 of our own Hyper-V drivers for older systems.
They detect Hyper-V and write a report to COM1. They do not add devices yet.
Connect COM1 of the VM to a named pipe on the host to read the report.

Windows NT 4.0 and Windows 2000
  1. Open the NT folder. Right-click HVBUS.INF and select Install.
  2. Run "net start hvbus" to load the driver and "net stop hvbus" to unload it.
  To see which build is installed, open the Properties of
  %SystemRoot%\System32\drivers\hvbus.sys and select the Version tab.
  The first COM1 line also shows the build.
  If the Install command does not make the service on NT 4.0, double-click
  HVBUS.REG, copy HVBUS.SYS to %SystemRoot%\System32\drivers, and restart.

Windows NT 3.51
  Copy HVBUS.SYS to %SystemRoot%\System32\drivers. Make the values in
  HVBUS.REG with Regedt32, then restart.

Windows 95, 98 and Me
  Open the WIN9X folder. Right-click HVBUS.INF, select Install, and restart.
  The driver reports during the boot.

Source code and the full test procedure: docs/DRIVERS-DETAILS.md in the
Hyper-VMware repository. License: AGPL-3.0-only.
