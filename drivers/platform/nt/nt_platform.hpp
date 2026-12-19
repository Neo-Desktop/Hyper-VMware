// SPDX-License-Identifier: AGPL-3.0-only
// The NT platform layer: hvbus.sys on NT 3.51 and NT4 (and, until the WDM layer exists, Windows 2000).
#pragma once

#include "hv/guest/x86.hpp"

namespace hv::nt {

/// HvPlatform for the NT kernel. Logs go to the kernel debugger and to COM1.
class NtPlatform final : public x86::GuestPlatformBase {
public:
    /// Makes the platform object. constexpr, so the global object needs no constructor call at load time.
    constexpr NtPlatform() = default;

    /// Prepares COM1 for logging.
    void Init() { com1_.Init(); }

    /// Allocates contiguous non-paged memory below 4 GB and looks up its physical address.
    bool AllocContiguous(usize bytes, PhysicalBlock& out) override;

    /// Frees memory from AllocContiguous.
    void FreeContiguous(PhysicalBlock& block) override;

    /// Writes one line to the kernel debugger and to COM1.
    void LogLine(const char* text) override;

private:
    x86::SerialPort com1_{0x3F8};
};

}  // namespace hv::nt
