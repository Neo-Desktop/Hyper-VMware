// SPDX-License-Identifier: AGPL-3.0-only
// A fake HvPlatform for host tests: scripted CPUID leaves and MSRs, and a captured log.
#pragma once

#include <cstdlib>
#include <map>
#include <string>
#include <vector>

#include "hv/platform.hpp"

/// An HvPlatform whose CPUID results and MSR values come from the test.
class FakePlatform final : public hv::HvPlatform {
public:
    std::map<hv::u32, hv::CpuidRegs> leaves;
    std::map<hv::u32, hv::u64> msrs;
    std::vector<hv::u32> msrReads;
    std::vector<std::string> log;

    /// Returns the scripted leaf, or zeros for a leaf that the test did not set.
    hv::CpuidRegs Cpuid(hv::u32 leaf) override {
        auto it = leaves.find(leaf);
        return it == leaves.end() ? hv::CpuidRegs{} : it->second;
    }

    /// Records the read and returns the scripted value. An unknown MSR aborts, like a #GP in a real guest.
    hv::u64 ReadMsr(hv::u32 msr) override {
        msrReads.push_back(msr);
        auto it = msrs.find(msr);
        if (it == msrs.end()) {
            std::abort();
        }
        return it->second;
    }

    /// Stores the value.
    void WriteMsr(hv::u32 msr, hv::u64 value) override { msrs[msr] = value; }

    /// Allocates with the C library and uses the virtual address as the physical address.
    bool AllocContiguous(hv::usize bytes, hv::PhysicalBlock& out) override {
        void* p = std::aligned_alloc(4096, (bytes + 4095) & ~hv::usize{4095});
        out = hv::PhysicalBlock{p, reinterpret_cast<hv::u64>(p), bytes};
        return p != nullptr;
    }

    /// Frees memory from AllocContiguous.
    void FreeContiguous(hv::PhysicalBlock& block) override {
        std::free(block.virt);
        block = hv::PhysicalBlock{};
    }

    /// Captures the log line.
    void LogLine(const char* text) override { log.emplace_back(text); }

    /// Scripts the CPUID leaves of a Hyper-V host with the given privilege mask.
    void ScriptHyperV(hv::u32 privileges) {
        leaves[0x1] = {0, 0, 1u << 31, 0};
        leaves[0x40000000] = {0x4000000A, 0x7263694D, 0x666F736F, 0x76482074};  // "Microsoft Hv"
        leaves[0x40000001] = {0x31237648, 0, 0, 0};                             // "Hv#1"
        leaves[0x40000002] = {26100, (10u << 16) | 0, 0, 0};
        leaves[0x40000003] = {privileges, 0, 0, 0};
    }
};
