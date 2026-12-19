// SPDX-License-Identifier: AGPL-3.0-only
#include "nt_platform.hpp"

#include "ntmin.h"

namespace hv::nt {

bool NtPlatform::AllocContiguous(usize bytes, PhysicalBlock& out) {
    void* virt = MmAllocateContiguousMemory(static_cast<u32>(bytes), 0xFFFFFFFFull);
    if (virt == nullptr) {
        return false;
    }
    out = PhysicalBlock{virt, MmGetPhysicalAddress(virt), bytes};
    return true;
}

void NtPlatform::FreeContiguous(PhysicalBlock& block) {
    if (block.virt != nullptr) {
        MmFreeContiguousMemory(block.virt);
        block = PhysicalBlock{};
    }
}

void NtPlatform::LogLine(const char* text) {
    DbgPrint("%s\n", text);
    com1_.WriteLine(text);
}

}  // namespace hv::nt
