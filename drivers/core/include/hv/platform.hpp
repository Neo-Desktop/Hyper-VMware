// SPDX-License-Identifier: AGPL-3.0-only
// The interface between the portable core and one guest operating system.
#pragma once

#include "hv/types.hpp"

namespace hv {

/// The four registers that one CPUID instruction returns.
struct CpuidRegs {
    u32 eax;
    u32 ebx;
    u32 ecx;
    u32 edx;
};

/// A block of locked memory with a known guest physical address.
struct PhysicalBlock {
    void* virt;
    u64 phys;
    usize bytes;
};

/// Services that the portable core needs from the guest operating system.
/// Each platform layer (VxD, NT, WDM, DOS JLM) implements this class once.
/// The core calls these functions only during setup and teardown, so the virtual calls are not in the packet path.
class HvPlatform {
public:
    /// Runs the CPUID instruction for one leaf and returns the four registers.
    virtual CpuidRegs Cpuid(u32 leaf) = 0;

    /// Reads a model-specific register.
    virtual u64 ReadMsr(u32 msr) = 0;

    /// Writes a model-specific register.
    virtual void WriteMsr(u32 msr, u64 value) = 0;

    /// Allocates locked, physically contiguous, page-aligned memory. Returns false when no memory is available.
    virtual bool AllocContiguous(usize bytes, PhysicalBlock& out) = 0;

    /// Frees memory that AllocContiguous returned.
    virtual void FreeContiguous(PhysicalBlock& block) = 0;

    /// Writes one complete log line. The text has no line ending.
    virtual void LogLine(const char* text) = 0;

protected:
    /// Prevents deletion through the interface. Platform objects live in static storage.
    ~HvPlatform() = default;
};

}  // namespace hv
