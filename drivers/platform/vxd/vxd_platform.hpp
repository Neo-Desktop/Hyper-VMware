// SPDX-License-Identifier: AGPL-3.0-only
// The VxD platform layer: HVBUS.VXD on Windows 95, 98 and Me.
#pragma once

#include "hv/guest/x86.hpp"

namespace hv::vxd {

/// HvPlatform for the Windows 9x VMM. Logs go to COM1.
/// Phase 0 needs no memory. Phase 2 adds _PageAllocate for contiguous memory.
class VxdPlatform final : public x86::SerialLogPlatform {
public:
    /// Makes the platform object. constexpr, so the global object needs no constructor call at load time.
    constexpr VxdPlatform() = default;

    /// Returns false: the phase 0 VxD does not allocate memory.
    bool AllocContiguous(usize bytes, PhysicalBlock& out) override;

    /// Does nothing: nothing is allocated.
    void FreeContiguous(PhysicalBlock& block) override;

    /// Writes one line to COM1.
    void LogLine(const char* text) override;
};

}  // namespace hv::vxd
