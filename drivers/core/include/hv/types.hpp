// SPDX-License-Identifier: AGPL-3.0-only
// Fixed-size integer types for freestanding guest code. The guest targets have no C++ standard library.
#pragma once

namespace hv {

using u8 = unsigned char;
using u16 = unsigned short;
using u32 = unsigned int;
using u64 = unsigned long long;
using i32 = int;
using usize = decltype(sizeof(0));

static_assert(sizeof(u16) == 2 && sizeof(u32) == 4 && sizeof(u64) == 8, "unexpected integer sizes");

}  // namespace hv
