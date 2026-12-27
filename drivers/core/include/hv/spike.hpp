// SPDX-License-Identifier: AGPL-3.0-only
// The phase 0 and phase 1 probe: it reads, but never changes, the state that VMBus will need.
#pragma once

#include "hv/platform.hpp"

namespace hv {

/// Detects Hyper-V and logs the hypervisor version, the privileges, the local APIC state and the SynIC MSRs.
/// It reads only MSRs that the privilege mask allows, so it cannot cause a general protection fault.
/// Returns true when the guest runs on Hyper-V.
bool RunProbe(HvPlatform& platform, const char* platformName);

}  // namespace hv
