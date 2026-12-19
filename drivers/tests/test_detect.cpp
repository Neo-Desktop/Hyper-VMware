// SPDX-License-Identifier: AGPL-3.0-only
#include "check.hpp"
#include "fake_platform.hpp"
#include "hv/hyperv_detect.hpp"
#include "hv/msr.hpp"
#include "hv/spike.hpp"

TEST(DetectsHyperV) {
    FakePlatform p;
    p.ScriptHyperV(hv::kPrivSynic | hv::kPrivHypercallMsrs);
    hv::HypervisorInfo info;
    EXPECT(hv::DetectHyperV(p, info));
    EXPECT_STREQ(info.vendor, "Microsoft Hv");
    EXPECT(info.versionMajor == 10 && info.build == 26100);
    EXPECT(info.CanRunVmbus());
}

TEST(RejectsBareMetal) {
    FakePlatform p;
    hv::HypervisorInfo info;
    EXPECT(!hv::DetectHyperV(p, info));
    EXPECT(!info.hypervisorBit);
}

TEST(RejectsOtherHypervisors) {
    FakePlatform p;
    p.leaves[0x1] = {0, 0, 1u << 31, 0};
    p.leaves[0x40000000] = {0x40000001, 0x61774d56, 0x4d566572, 0x65726177};  // "VMwareVMware"
    p.leaves[0x40000001] = {0x12345678, 0, 0, 0};
    hv::HypervisorInfo info;
    EXPECT(!hv::DetectHyperV(p, info));
    EXPECT_STREQ(info.vendor, "VMwareVMware");
}

TEST(DoesNotReadLeavesAboveTheMaximum) {
    FakePlatform p;
    p.ScriptHyperV(0xFFFFFFFF);
    p.leaves[0x40000000].eax = 0x40000001;  // Only the interface leaf exists.
    hv::HypervisorInfo info;
    EXPECT(hv::DetectHyperV(p, info));
    EXPECT(info.privileges == 0);
    EXPECT(!info.CanRunVmbus());
}

TEST(ProbeReadsOnlyAllowedMsrs) {
    FakePlatform p;
    p.ScriptHyperV(hv::kPrivHypercallMsrs);  // No SynIC privilege.
    p.msrs[hv::kMsrApicBase] = 0xFEE00900;
    p.msrs[hv::kMsrGuestOsId] = 0;
    p.msrs[hv::kMsrHypercall] = 0;
    EXPECT(hv::RunProbe(p, "test"));  // An SCONTROL read would abort the test.
    for (auto msr : p.msrReads) {
        EXPECT(msr != hv::kMsrSControl);
    }
    bool sawApic = false;
    for (auto& line : p.log) {
        sawApic |= line.find("local APIC enabled") != std::string::npos;
    }
    EXPECT(sawApic);
}

TEST(ProbeLogsSynicWhenAllowed) {
    FakePlatform p;
    p.ScriptHyperV(hv::kPrivSynic | hv::kPrivHypercallMsrs);
    for (hv::u32 msr : std::initializer_list<hv::u32>{hv::kMsrApicBase, hv::kMsrGuestOsId, hv::kMsrHypercall, hv::kMsrSControl, hv::kMsrSVersion,
                        hv::kMsrSimp, hv::kMsrSiefp, hv::kMsrSint0 + 2}) {
        p.msrs[msr] = 0;
    }
    p.msrs[hv::kMsrSVersion] = 1;
    EXPECT(hv::RunProbe(p, "test"));
    EXPECT(p.log.back() == "hvbus: probe done, Hyper-V found");
    EXPECT(p.log.size() == 7);
}
