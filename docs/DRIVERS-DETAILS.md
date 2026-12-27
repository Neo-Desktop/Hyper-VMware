# Guest drivers: details

## 1. Folder layout

```
drivers/
  CMakeLists.txt, CMakePresets.json   build; presets "host" and "guest"
  cmake/toolchains/                   guest toolchain files
  cd/                                 test disc: README.TXT and the hvdrivers.iso build
  core/include/hv/                    portable core headers
  core/include/hv/guest/              x86 helpers for guest builds only (CPUID, MSR, port I/O, COM1)
  core/src/                           portable core sources; runtime.cpp is for guest builds only
  platform/nt/                        hvbus.sys for NT 3.51, NT4 and Windows 2000
  platform/vxd/                       HVBUS.VXD for Windows 95, 98 and ME
  tests/                              host unit tests with a fake platform
  bench/                              benchmarks, run outside CI
```

## 2. Build

CI builds the guest drivers in the clang-retro image (`ghcr.io/clang-retro/win32`). Any clang 18 or later with lld and `llvm-dlltool` also builds them. The VxD also needs [JWlink](https://github.com/Baron-von-Riedesel/JWlink), because lld cannot write the LE format. Build it with `make -f GccUnix.mak`, then put `jwlink` on `PATH` or set `JWLINK_DIR`. Without JWlink, CMake skips the VxD and builds the rest. CI builds JWlink from a fixed commit and caches it.

```
cd drivers
cmake --preset host && cmake --build --preset host && ctest --preset host   # unit tests
cmake --preset guest && cmake --build --preset guest                       # build/guest/platform/nt/hvbus.sys
                                                                           # build/guest/platform/vxd/hvbus.vxd
                                                                           # build/guest/cd/hvdrivers.iso
```

The NT driver imports only from `ntoskrnl.exe`. The import library comes from `platform/nt/ntoskrnl.def`, our own list of the functions that the driver calls. CI fails if the driver imports anything else. The linker writes the PE checksum (`-Xlink=-release`): Windows 2000 does not load a driver whose checksum is 0, and reports error 0xC0000221. CI fails if the checksum is 0.

Each driver logs its build ID first, for example `hvbus: build 0.1.42 (eb72ea4)`: the version, the CI run number and the commit. `hvbus.sys` also has a version resource with the same ID (Properties > Version). CMake makes `hv/build_id.h` from `cmake/templates/build_id.h.in` at configure time, so a local build shows the commit of the last configure. The NT INF always replaces `hvbus.sys` (copy flag 0x4), so a new disc installs over an old build.

The VxD is made in two steps. clang compiles the same core to COFF objects, with the same flags as the NT driver. JWlink links them with `platform/vxd/hvbus.lnk` into an LE file with module type 0x38000 (a Windows 9x VxD that loads statically or through VXDLDR). Export ordinal 1 is `HVBUS_DDB`, the Device Descriptor Block. CI checks the LE signature, the module type and the DDB name.

Each driver has an INF file for the right-click Install command: `platform/nt/hvbus.inf` (NT 4.0 and Windows 2000, a demand-start service) and `platform/vxd/hvbus.inf` (Windows 9x, a `StaticVxD` registry value that loads at the next restart). The build copies each INF next to its driver.

When `xorriso` is on `PATH`, the build also writes `hvdrivers.iso`, a test disc with ISO 9660 level 1 and Joliet names. It has `README.TXT`, `NT\` (`HVBUS.SYS`, `HVBUS.INF`, `HVBUS.REG`) and `WIN9X\` (`HVBUS.VXD`, `HVBUS.INF`). CI checks this file list and uploads the disc with the drivers. INF, REG and TXT files keep CR LF line endings (`drivers/.gitattributes`). This disc is for driver tests. The Guest Additions disc will take the same files later.

## 3. Kernel code rules

The toolchain file sets these rules for all guest code:

- No SSE, MMX or x87 instructions (`-mgeneral-regs-only`). Windows 95 to 2000 do not save that state for kernel code, but the guest CPU has it.
- i486 instructions only (`-march=i486`).
- No exceptions, no RTTI, no thread-safe statics, no stack probes, no stack protector. There is no runtime for them.
- No global constructors. Global objects are `constinit`, so the loader only copies their data.
- No 64-bit division. The formatter prints 64-bit values in hexadecimal with shifts only, so the drivers need no `__udivdi3`.
- Headers for OS interfaces are our own, written from public documentation (`platform/nt/include/ntmin.h`, `platform/vxd/vmm.h`). Do not copy DDK headers.
- Each function has a summary comment above it.

## 4. Phase 0 test in a VM

### 4.1 NT4 or Windows 2000

1. On the host, connect COM1 of the VM to a named pipe:
   `Set-VMComPort -VMName <vm> -Number 1 -Path \\.\pipe\hvbus`
2. For NT 3.51 and NT4, turn on processor compatibility for older systems while the VM is off:
   `Set-VMProcessor -VMName <vm> -CompatibilityForOlderOperatingSystemsEnabled $true`
   For NT4, select "MPS Uniprocessor PC" as the computer type in text-mode setup. That HAL uses the local APIC, which the VMBus driver needs for interrupts. "Standard PC" also works, but then the driver may have to poll.
   For NT4 without a service pack (build 1381), also set 1 processor and 64 MB of static memory before setup. With more memory, the first boot after text-mode setup stops with STOP 0x0A (IRQL_NOT_LESS_OR_EQUAL) in `ntoskrnl.exe`. Install Service Pack 6a before you give the VM more memory.
   `Set-VMMemory -VMName <vm> -DynamicMemoryEnabled $false -StartupBytes 64MB`
   `Set-VMProcessor -VMName <vm> -Count 1`
3. Insert `hvdrivers.iso` in the VM. On NT4 and Windows 2000, open `NT\` on the disc, right-click `HVBUS.INF` and select Install. This copies the driver and makes the service.
4. If the Install command does not make the service (possible on NT4), or on NT 3.51: copy `HVBUS.SYS` to `%SystemRoot%\System32\drivers`, then import `HVBUS.REG` (NT4) or make its values with Regedt32 (NT 3.51), and restart.
5. Connect a terminal to `\\.\pipe\hvbus` (for example PuTTY, serial line `\\.\pipe\hvbus`).
6. In the guest, run `net start hvbus`. Then run `net stop hvbus`.

Expected COM1 output (the values change with the host):

```
hvbus: build 0.1.42 (eb72ea4)
hvbus: probe start on NT
hv: vendor "Microsoft Hv" maxleaf 4000000c hyperv yes
hv: host 10.0 build 26100 privileges 00002e7f synic yes hypercall yes vmbus possible
hvbus: IA32_APIC_BASE fee00900 (local APIC enabled)
hvbus: guest OS ID 0 hypercall MSR 0
hvbus: SCONTROL 0 SVERSION 1 SIMP 0 SIEFP 0 SINT2 10000
hvbus: probe done, Hyper-V found
hvbus: unload
```

### 4.2 Windows 95, 98 or ME

1. Do steps 1 and 2 of section 4.1 (COM1 pipe and processor compatibility).
2. Insert `hvdrivers.iso` in the VM. Open `WIN9X\` on the disc, right-click `HVBUS.INF` and select Install. Or, by hand: copy `HVBUS.VXD` to `C:\WINDOWS\SYSTEM` and add `device=hvbus.vxd` to the `[386Enh]` section of `SYSTEM.INI`.
3. Connect a terminal to `\\.\pipe\hvbus`, then restart the guest.

The VxD runs the probe at `Device_Init`, early in the boot. The output is the same as for NT, but the first line says `on Windows 9x` and there is no `unload` line, because a static VxD stays loaded. To remove it, run `rundll setupx.dll,InstallHinfSection DefaultUninstall 132 <disc>\WIN9X\HVBUS.INF`, or delete the SYSTEM.INI line if you added it by hand. If Windows does not start, start it in safe mode (F8), which does not load the VxD, and send the last COM1 lines.

### 4.3 What to record

Record the `IA32_APIC_BASE` line for each system. It is the first input of phase 1: if the local APIC is disabled, SynIC interrupts cannot arrive until a driver turns it on.

The probe only reads. It reads a Hyper-V MSR only when the privilege mask allows it, so it cannot cause a general protection fault.

### 4.4 Results

| System | Build | Host | Local APIC | SynIC (SCONTROL) | Result |
|---|---|---|---|---|---|
| Windows 2000 (5.00.2195) | 0.1.8 | 10.0 build 26100 | used by the multiprocessor HAL, `fee00800` | 1 (on) | Loads and unloads. Probe done, Hyper-V found. |
| NT4 (build 1381, no service pack) | 0.1.8 | 10.0 build 26100 | used by the MPS uniprocessor HAL (to confirm), `fee00900` | 1 (on) | Loads and unloads. Probe done, Hyper-V found. |
| Windows 98 | | | | | not tested |

Notes on the Windows 2000 result:

- Bit 11 of `IA32_APIC_BASE` is the global enable. It is on after a processor reset, so it does not show that the HAL uses the local APIC. The HAL tells that.
- Bit 8 (BSP) is clear, so `DriverEntry` ran on an application processor. The HAL started the other processors, so it is a multiprocessor HAL, and multiprocessor HALs use the local APIC. SynIC interrupts can arrive through it, so phase 1 on Windows 2000 needs no timer polling. Phase 2 must set up the SynIC on each processor that gets VMBus interrupts.
- The guest OS ID and the hypercall MSR are 0: Windows 2000 does not use Hyper-V. Our driver must write both before it can make a hypercall.

Notes on the NT4 result:

- This VM was installed with the "MPS Uniprocessor PC" computer type (to confirm: the Version tab of `%SystemRoot%\system32\hal.dll` shows the original file name `halapic.dll`). That HAL uses the local APIC and the I/O APIC, so SynIC interrupts can arrive on this VM without timer polling.
- An NT4 installed as "Standard PC" uses `hal.dll`, which uses the 8259 PIC and leaves the local APIC off in software. That is the hard case for phase 1: the driver must turn on the local APIC for the SynIC vector only, and keep LINT0 in virtual-wire mode so that the 8259 interrupts still arrive. If that fails, it uses timer polling.
- The `IA32_APIC_BASE` line cannot tell these two cases apart. Phase 1 adds the spurious-interrupt vector register (bit 8: software enable) and LVT LINT0 to the probe.

General:

- An image with PE checksum 0 fails with 0xC0000221 (`STATUS_IMAGE_CHECKSUM_MISMATCH`). Build 0.1.8 writes the checksum.

## 5. Benchmarks

`bench/ring_bench` writes and reads packets through a 256 KB ring that stays about half full. Results on the development container (x86-64, clang 18, `-O2`):

| Payload (bytes) | Before (ns per packet) | After (ns per packet) | After (MB/s) |
|---:|---:|---:|---:|
| 64 | 83.9 | 46.0 | 1391 |
| 512 | 91.1 | 55.3 | 9256 |
| 1514 | 127.6 | 88.9 | 17031 |
| 4096 | 199.3 | 161.0 | 25448 |

"Before" used a full fence (MFENCE) at each of the four ordering points of a write and a read. "After" uses one full fence for each write, where the writer must order its index store before it reads the reader's index. The other three points use release and acquire fences, which cost nothing on x86. The full fence must stay: without it, both sides could miss the change from empty to not empty.

## 6. Known limits of phase 0

- The NT driver runs on Windows 2000 as a legacy driver until the WDM layer exists.
- There is no Windows 3.x VxD (HVBUS.386), JLM or WDM build yet. HVBUS.386 needs a 3.x DDB and the 3.x LE module type, which JWlink makes with `format windows vxd` without `dynamic`.
- The phase 0 VxD keeps all code and data locked. Phase 2 adds init-only and pageable segments, and `_PageAllocate` for the ring buffers.
