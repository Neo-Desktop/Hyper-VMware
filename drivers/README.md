# Hyper-V guest drivers for older systems

Our own Hyper-V integration drivers for MS-DOS, Windows 3.x (enhanced mode), Windows 95, 98 and ME, NT 3.51, NT4 and Windows 2000. Microsoft never made integration services for most of these systems. One portable C++ core holds the VMBus logic. Thin platform layers connect it to each driver model.

Status: phase 0 (toolchain spike). `hvbus.sys` (NT) and `HVBUS.VXD` (Windows 9x) detect Hyper-V and log what VMBus will need. They do not connect to VMBus yet. The build also writes `hvdrivers.iso`, a test disc with both drivers and their INF files.

- Overview, plan and status: [docs/DRIVERS.md](../docs/DRIVERS.md)
- Build, test in a VM, code rules and benchmarks: [docs/DRIVERS-DETAILS.md](../docs/DRIVERS-DETAILS.md)
