// SPDX-License-Identifier: AGPL-3.0-only
#include "vxd_platform.hpp"

namespace hv::vxd {

bool VxdPlatform::AllocContiguous(usize, PhysicalBlock& out) {
    out = PhysicalBlock{};
    return false;
}

void VxdPlatform::FreeContiguous(PhysicalBlock& block) { block = PhysicalBlock{}; }

void VxdPlatform::LogLine(const char* text) { com1_.WriteLine(text); }

}  // namespace hv::vxd
