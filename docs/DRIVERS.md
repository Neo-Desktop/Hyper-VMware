# Guest drivers for older systems

## 1. Purpose

Hyper-V gives older guests only emulated devices: IDE disks, a VESA adapter with 4 MB of memory, a PS/2 mouse that needs capture, and a DEC 21140 network adapter. There is no sound, no time sync and no shutdown from the host. The `drivers/` folder adds our own integration drivers for these systems, so they get the synthetic devices that newer guests get.

| System | Driver model | Platform layer |
|---|---|---|
| MS-DOS (with JemmEx) | JEMM loadable module | `HVBUS.JLM` (planned) |
| Windows 3.x enhanced mode | VxD | `HVBUS.386` (planned) |
| Windows 95, 98, ME | VxD | `HVBUS.VXD` (phase 0 built, VM test pending) |
| NT 3.51, NT4 | Legacy kernel driver | `hvbus.sys` (phase 0 built, VM test pending) |
| Windows 2000 | WDM bus driver | `hvbus.sys` (planned; the NT driver runs there until then) |

## 2. Design in one paragraph

All protocol logic is in `drivers/core`, in freestanding C++ with no runtime. The core reaches the operating system only through the `hv::HvPlatform` interface. Each platform layer implements that interface once. The packet path (the VMBus ring buffer) uses plain classes with inline functions, so it has no virtual calls. Host unit tests run the core against a fake platform.

## 3. Plan

The full scope, with effort, risks and the roadmap, is in the scope document: [Hyper-V integration drivers: scope](https://claude.ai/artifact/CA8Cizp5ispJxfQrT8dV5C). Phase 0 checks the toolchain. Phase 1 checks how VMBus interrupts can reach guests that do not use the local APIC.

## 4. More information

See [DRIVERS-DETAILS.md](DRIVERS-DETAILS.md) for the build, the VM test procedure, the kernel code rules and the benchmark results.
