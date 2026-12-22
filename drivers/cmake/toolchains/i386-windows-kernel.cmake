# SPDX-License-Identifier: AGPL-3.0-only
# Toolchain for 32-bit Windows kernel code: NT drivers (linked by lld) and VxDs (COFF objects linked by JWlink).
# CI uses the clang from the clang-retro win32 image. Any clang 18 or later with lld also works.
set(CMAKE_SYSTEM_NAME Generic)
set(CMAKE_SYSTEM_PROCESSOR i386)
set(HV_GUEST ON CACHE BOOL "" FORCE)

set(HV_TARGET i386-pc-windows-gnu)
set(CMAKE_C_COMPILER clang)
set(CMAKE_CXX_COMPILER clang++)
set(CMAKE_C_COMPILER_TARGET ${HV_TARGET})
set(CMAKE_CXX_COMPILER_TARGET ${HV_TARGET})
set(CMAKE_TRY_COMPILE_TARGET_TYPE STATIC_LIBRARY)

find_program(HV_DLLTOOL NAMES llvm-dlltool llvm-dlltool-18 llvm-dlltool-19 llvm-dlltool-20 REQUIRED)
find_program(HV_WINDRES NAMES llvm-windres llvm-windres-18 llvm-windres-19 llvm-windres-20 REQUIRED)

# Kernel code rules (docs/DRIVERS-DETAILS.md, "Kernel code rules"):
# - no SSE, MMX or x87: Windows 95 to 2000 do not save that state for kernel code;
# - no exceptions, RTTI or thread-safe statics: there is no C++ runtime;
# - no stack probes and no stack protector: there is no __chkstk and no security cookie;
# - i486 instructions only, the lowest CPU that the oldest target needs.
set(HV_KERNEL_FLAGS
    "-march=i486 -mgeneral-regs-only -ffreestanding -fno-builtin-printf -fno-exceptions -fno-rtti \
-fno-threadsafe-statics -fno-asynchronous-unwind-tables -fno-stack-protector -mno-stack-arg-probe \
-fno-pic -Os -Wall -Wextra -Werror")
set(CMAKE_C_FLAGS_INIT "${HV_KERNEL_FLAGS}")
set(CMAKE_CXX_FLAGS_INIT "${HV_KERNEL_FLAGS}")
