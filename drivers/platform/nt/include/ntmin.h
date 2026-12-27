// SPDX-License-Identifier: AGPL-3.0-only
// The few NT kernel types and functions that hvbus.sys uses, written from the public documentation.
// This is not a copy of the Windows DDK headers. Layouts are for 32-bit x86, NT 3.51 to Windows 2000.
#pragma once

#include "hv/types.hpp"

#define NTAPI __attribute__((stdcall))

typedef hv::i32 NTSTATUS;
inline constexpr NTSTATUS STATUS_SUCCESS = 0;
inline constexpr NTSTATUS STATUS_NO_SUCH_DEVICE = static_cast<NTSTATUS>(0xC000000E);

struct UNICODE_STRING {
    hv::u16 Length;
    hv::u16 MaximumLength;
    wchar_t* Buffer;
};

struct DRIVER_OBJECT;
typedef void(NTAPI* PDRIVER_UNLOAD)(DRIVER_OBJECT* driver);

/// The start of DRIVER_OBJECT, up to DriverUnload. The driver writes only DriverUnload.
struct DRIVER_OBJECT {
    hv::u16 Type;
    hv::u16 Size;
    void* DeviceObject;
    hv::u32 Flags;
    void* DriverStart;
    hv::u32 DriverSize;
    void* DriverSection;
    void* DriverExtension;
    UNICODE_STRING DriverName;
    UNICODE_STRING* HardwareDatabase;
    void* FastIoDispatch;
    void* DriverInit;
    void* DriverStartIo;
    PDRIVER_UNLOAD DriverUnload;
};
static_assert(__builtin_offsetof(DRIVER_OBJECT, DriverUnload) == 0x34, "DRIVER_OBJECT layout is wrong");

extern "C" {

/// Writes formatted text to the kernel debugger.
hv::u32 DbgPrint(const char* format, ...);

/// Allocates physically contiguous, non-paged memory below the highest acceptable address.
void* NTAPI MmAllocateContiguousMemory(hv::u32 numberOfBytes, hv::u64 highestAcceptableAddress);

/// Frees memory from MmAllocateContiguousMemory.
void NTAPI MmFreeContiguousMemory(void* baseAddress);

/// Returns the physical address of a non-paged virtual address.
hv::u64 NTAPI MmGetPhysicalAddress(void* baseAddress);

}  // extern "C"
