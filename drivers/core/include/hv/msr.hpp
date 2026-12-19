// SPDX-License-Identifier: AGPL-3.0-only
// Model-specific registers that the drivers read or write.
#pragma once

#include "hv/types.hpp"

namespace hv {

enum Msr : u32 {
    kMsrApicBase = 0x0000001B,      ///< IA32_APIC_BASE. Bit 11 enables the local APIC.
    kMsrGuestOsId = 0x40000000,     ///< HV_X64_MSR_GUEST_OS_ID.
    kMsrHypercall = 0x40000001,     ///< HV_X64_MSR_HYPERCALL. Bit 0 enables the hypercall page.
    kMsrVpIndex = 0x40000002,       ///< HV_X64_MSR_VP_INDEX.
    kMsrSControl = 0x40000080,      ///< HV_X64_MSR_SCONTROL. Bit 0 enables the SynIC.
    kMsrSVersion = 0x40000081,      ///< HV_X64_MSR_SVERSION.
    kMsrSiefp = 0x40000082,         ///< HV_X64_MSR_SIEFP: the event flags page.
    kMsrSimp = 0x40000083,          ///< HV_X64_MSR_SIMP: the message page.
    kMsrEom = 0x40000084,           ///< HV_X64_MSR_EOM: end of message.
    kMsrSint0 = 0x40000090,         ///< HV_X64_MSR_SINT0. SINTn is kMsrSint0 + n.
};

inline constexpr u64 kApicBaseEnable = 1ull << 11;

}  // namespace hv
