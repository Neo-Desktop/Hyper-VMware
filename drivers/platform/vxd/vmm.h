// SPDX-License-Identifier: AGPL-3.0-only
// The few Virtual Machine Manager (VMM) definitions that HVBUS.VXD uses, written from the public documentation.
// This is not a copy of the Windows DDK headers. Layouts are for the Windows 95, 98 and Me VMM.
#pragma once

#include "hv/types.hpp"

namespace hv::vxd {

/// The Device Descriptor Block (DDB). The VMM finds it through export ordinal 1 of the VxD.
/// This is the Windows 95 layout (SDK version 4.0). Windows 3.x uses the first 0x38 bytes only.
struct Ddb {
    u32 next;                  ///< The VMM links loaded VxDs here.
    u16 sdkVersion;            ///< 0x0400 for Windows 95 and later.
    u16 requiredDeviceNumber;  ///< 0: no fixed device ID, so no other VxD can call our services by ID.
    u8 majorVersion;
    u8 minorVersion;
    u16 flags;
    char name[8];              ///< Padded with spaces, not terminated.
    u32 initOrder;
    void (*controlProc)();     ///< Gets the system control messages. See ControlMessage.
    u32 v86ApiProc;
    u32 pmApiProc;
    u32 v86ApiCsIp;
    u32 pmApiCsIp;
    u32 referenceData;
    u32 serviceTable;
    u32 serviceTableSize;
    u32 win32ServiceTable;     ///< Windows 95 and later.
    u32 prev;                  ///< The marker 'Prev'.
    u32 size;                  ///< sizeof(Ddb).
    u32 reserved1;             ///< The marker 'Rsv1'.
    u32 reserved2;             ///< The marker 'Rsv2'.
    u32 reserved3;             ///< The marker 'Rsv3'.
};
static_assert(sizeof(Ddb) == 0x50, "the Windows 95 DDB is 0x50 bytes");

/// The SDK version for a Windows 95 VxD.
inline constexpr u16 kDdbSdkVersion4 = 0x0400;

/// The init order for a VxD that has no order dependency.
inline constexpr u32 kUndefinedInitOrder = 0x80000000;

/// Makes a four-character marker value, as the DDB markers use.
constexpr u32 Marker(char a, char b, char c, char d) {
    return static_cast<u32>(static_cast<u8>(a)) << 24 | static_cast<u32>(static_cast<u8>(b)) << 16 |
           static_cast<u32>(static_cast<u8>(c)) << 8 | static_cast<u32>(static_cast<u8>(d));
}

/// System control messages. The VMM puts the message in EAX and the current VM handle in EBX.
/// The control procedure clears the carry flag for success and sets it for failure.
enum ControlMessage : u32 {
    kSysCriticalInit = 0x00,
    kDeviceInit = 0x01,
    kInitComplete = 0x02,
    kSysDynamicDeviceInit = 0x1B,  ///< A dynamic VxD (VXDLDR) gets this instead of the three init messages.
    kSysDynamicDeviceExit = 0x1C,
};

}  // namespace hv::vxd
