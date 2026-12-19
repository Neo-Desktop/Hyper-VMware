// SPDX-License-Identifier: AGPL-3.0-only
#include "hv/spike.hpp"

#include "hv/format.hpp"
#include "hv/hyperv_detect.hpp"
#include "hv/msr.hpp"

namespace hv {

bool RunProbe(HvPlatform& platform, const char* platformName) {
    LogF(platform, "hvbus: probe start on %s", platformName);
    HypervisorInfo info;
    const bool onHyperV = DetectHyperV(platform, info);
    LogHypervisorInfo(platform, info);

    // The local APIC state answers the interrupt question of spike 1: SynIC interrupts arrive through it.
    const u64 apicBase = platform.ReadMsr(kMsrApicBase);
    LogF(platform, "hvbus: IA32_APIC_BASE %llx (local APIC %s)", apicBase,
         (apicBase & kApicBaseEnable) ? "enabled" : "disabled");

    if (onHyperV && (info.privileges & kPrivHypercallMsrs) != 0) {
        LogF(platform, "hvbus: guest OS ID %llx hypercall MSR %llx", platform.ReadMsr(kMsrGuestOsId),
             platform.ReadMsr(kMsrHypercall));
    }
    if (onHyperV && (info.privileges & kPrivSynic) != 0) {
        LogF(platform, "hvbus: SCONTROL %llx SVERSION %llx SIMP %llx SIEFP %llx SINT2 %llx",
             platform.ReadMsr(kMsrSControl), platform.ReadMsr(kMsrSVersion), platform.ReadMsr(kMsrSimp),
             platform.ReadMsr(kMsrSiefp), platform.ReadMsr(kMsrSint0 + 2));
    }
    platform.LogLine(onHyperV ? "hvbus: probe done, Hyper-V found" : "hvbus: probe done, Hyper-V not found");
    return onHyperV;
}

}  // namespace hv
