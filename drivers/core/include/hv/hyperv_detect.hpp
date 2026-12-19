// SPDX-License-Identifier: AGPL-3.0-only
// Detection of Hyper-V through the CPUID hypervisor leaves.
#pragma once

#include "hv/platform.hpp"

namespace hv {

/// CPUID leaves that Hyper-V defines (Hypervisor Top Level Functional Specification).
enum CpuidLeaf : u32 {
    kLeafFeatures = 0x00000001,
    kLeafVendor = 0x40000000,
    kLeafInterface = 0x40000001,
    kLeafVersion = 0x40000002,
    kLeafPrivileges = 0x40000003,
};

/// Bits of the partition privilege mask (CPUID 0x40000003 EAX) that the drivers use.
enum PrivilegeBit : u32 {
    kPrivVpRuntime = 1u << 0,
    kPrivTimeRefCount = 1u << 1,
    kPrivSynic = 1u << 2,
    kPrivSynthTimers = 1u << 3,
    kPrivApicMsrs = 1u << 4,
    kPrivHypercallMsrs = 1u << 5,
    kPrivVpIndex = 1u << 6,
    kPrivReferenceTsc = 1u << 9,
    kPrivGuestIdle = 1u << 10,
};

/// The "Hv#1" interface signature in CPUID 0x40000001 EAX.
inline constexpr u32 kHvInterfaceSignature = 0x31237648;

/// What CPUID tells about the hypervisor.
struct HypervisorInfo {
    bool hypervisorBit;     ///< CPUID 1 ECX bit 31 is set.
    bool isHyperV;          ///< The interface signature is "Hv#1".
    char vendor[13];        ///< The vendor string, for example "Microsoft Hv".
    u32 maxLeaf;            ///< The highest hypervisor leaf.
    u32 build;              ///< The host build number.
    u16 versionMajor;       ///< The host major version.
    u16 versionMinor;       ///< The host minor version.
    u32 privileges;         ///< The low 32 bits of the partition privilege mask.

    /// Returns true when the SynIC and the hypercall MSRs are both available. VMBus needs both.
    bool CanRunVmbus() const {
        return isHyperV && (privileges & kPrivSynic) != 0 && (privileges & kPrivHypercallMsrs) != 0;
    }
};

/// Reads the hypervisor leaves through the platform and fills info.
/// Returns true when the guest runs on Hyper-V. The function never reads a leaf above the reported maximum.
bool DetectHyperV(HvPlatform& platform, HypervisorInfo& info);

/// Writes a one-line summary of info to the platform log.
void LogHypervisorInfo(HvPlatform& platform, const HypervisorInfo& info);

}  // namespace hv
