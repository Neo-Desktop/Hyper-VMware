# Guest drivers: details

## 1. Folder layout

```
drivers/
  CMakeLists.txt, CMakePresets.json   build; presets "host" and "nt"
  cmake/toolchains/                   guest toolchain files
  core/include/hv/                    portable core headers
  core/include/hv/guest/              x86 helpers for guest builds only (CPUID, MSR, port I/O, COM1)
  core/src/                           portable core sources; runtime.cpp is for guest builds only
  platform/nt/                        hvbus.sys for NT 3.51, NT4 and Windows 2000
  tests/                              host unit tests with a fake platform
  bench/                              benchmarks, run outside CI
```

## 2. Build

CI builds the guest drivers in the clang-retro image (`ghcr.io/clang-retro/win32`). Any clang 18 or later with lld and `llvm-dlltool` also builds them.

```
cd drivers
cmake --preset host && cmake --build --preset host && ctest --preset host   # unit tests
cmake --preset nt && cmake --build --preset nt                             # build/nt/platform/nt/hvbus.sys
```

The NT driver imports only from `ntoskrnl.exe`. The import library comes from `platform/nt/ntoskrnl.def`, our own list of the functions that the driver calls. CI fails if the driver imports anything else.

## 3. Kernel code rules

The toolchain file sets these rules for all guest code:

- No SSE, MMX or x87 instructions (`-mgeneral-regs-only`). Windows 95 to 2000 do not save that state for kernel code, but the guest CPU has it.
- i486 instructions only (`-march=i486`).
- No exceptions, no RTTI, no thread-safe statics, no stack probes, no stack protector. There is no runtime for them.
- No global constructors. Global objects are `constinit`, so the loader only copies their data.
- No 64-bit division. The formatter prints 64-bit values in hexadecimal with shifts only, so the drivers need no `__udivdi3`.
- Headers for OS interfaces are our own, written from public documentation (`platform/nt/include/ntmin.h`). Do not copy DDK headers.
- Each function has a summary comment above it.

## 4. Phase 0 test in a VM (NT4 or Windows 2000)

1. On the host, connect COM1 of the VM to a named pipe:
   `Set-VMComPort -VMName <vm> -Number 1 -Path \\.\pipe\hvbus`
2. For NT 3.51 and NT4, turn on processor compatibility for older systems while the VM is off:
   `Set-VMProcessor -VMName <vm> -CompatibilityForOlderOperatingSystemsEnabled $true`
3. Copy `hvbus.sys` to `%SystemRoot%\System32\drivers` in the guest.
4. Make the service key. On NT4 and Windows 2000, import `drivers/platform/nt/hvbus.reg`. On NT 3.51, make the same values with Regedt32.
5. Connect a terminal to `\\.\pipe\hvbus` (for example PuTTY, serial line `\\.\pipe\hvbus`).
6. In the guest, run `net start hvbus`. Then run `net stop hvbus`.

Expected COM1 output (the values change with the host):

```
hvbus: probe start on NT
hv: vendor "Microsoft Hv" maxleaf 4000000c hyperv yes
hv: host 10.0 build 26100 privileges 00002e7f synic yes hypercall yes vmbus possible
hvbus: IA32_APIC_BASE fee00900 (local APIC enabled)
hvbus: guest OS ID 0 hypercall MSR 0
hvbus: SCONTROL 0 SVERSION 1 SIMP 0 SIEFP 0 SINT2 10000
hvbus: probe done, Hyper-V found
hvbus: unload
```

Record the `IA32_APIC_BASE` line for each system. It is the first input of phase 1: if the local APIC is disabled, SynIC interrupts cannot arrive until a driver turns it on.

The probe only reads. It reads a Hyper-V MSR only when the privilege mask allows it, so it cannot cause a general protection fault.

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

- The image has no PE checksum. NT does not check it for demand-start drivers. Check boot-start loading in phase 2.
- The NT driver runs on Windows 2000 as a legacy driver until the WDM layer exists.
- There is no VxD, JLM or WDM build yet. The VxD build needs JWlink for the LE format.
