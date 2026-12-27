// SPDX-License-Identifier: AGPL-3.0-only
#include "hv/hyperv_detect.hpp"

#include "hv/format.hpp"

namespace hv {

bool DetectHyperV(HvPlatform& platform, HypervisorInfo& info) {
    info = HypervisorInfo{};
    info.hypervisorBit = (platform.Cpuid(kLeafFeatures).ecx & (1u << 31)) != 0;
    if (!info.hypervisorBit) {
        return false;
    }

    const CpuidRegs vendor = platform.Cpuid(kLeafVendor);
    info.maxLeaf = vendor.eax;
    __builtin_memcpy(info.vendor + 0, &vendor.ebx, 4);
    __builtin_memcpy(info.vendor + 4, &vendor.ecx, 4);
    __builtin_memcpy(info.vendor + 8, &vendor.edx, 4);
    info.vendor[12] = '\0';

    if (info.maxLeaf < kLeafInterface) {
        return false;
    }
    info.isHyperV = platform.Cpuid(kLeafInterface).eax == kHvInterfaceSignature;
    if (!info.isHyperV) {
        return false;
    }

    if (info.maxLeaf >= kLeafVersion) {
        const CpuidRegs version = platform.Cpuid(kLeafVersion);
        info.build = version.eax;
        info.versionMajor = static_cast<u16>(version.ebx >> 16);
        info.versionMinor = static_cast<u16>(version.ebx & 0xFFFF);
    }
    if (info.maxLeaf >= kLeafPrivileges) {
        info.privileges = platform.Cpuid(kLeafPrivileges).eax;
    }
    return true;
}

void LogHypervisorInfo(HvPlatform& platform, const HypervisorInfo& info) {
    if (!info.hypervisorBit) {
        platform.LogLine("hv: no hypervisor");
        return;
    }
    LogF(platform, "hv: vendor \"%s\" maxleaf %08x hyperv %s", info.vendor, info.maxLeaf, info.isHyperV ? "yes" : "no");
    if (info.isHyperV) {
        LogF(platform, "hv: host %u.%u build %u privileges %08x synic %s hypercall %s vmbus %s", info.versionMajor,
             info.versionMinor, info.build, info.privileges, (info.privileges & kPrivSynic) ? "yes" : "no",
             (info.privileges & kPrivHypercallMsrs) ? "yes" : "no", info.CanRunVmbus() ? "possible" : "not possible");
    }
}

}  // namespace hv
