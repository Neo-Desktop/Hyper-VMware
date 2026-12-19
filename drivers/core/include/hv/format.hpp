// SPDX-License-Identifier: AGPL-3.0-only
// A small printf-style formatter for guest code. It needs no C runtime and no 64-bit division.
#pragma once

#include <stdarg.h>

#include "hv/types.hpp"

namespace hv {

/// Formats text into buffer and always ends it with a zero byte.
/// Supports %s, %c, %d, %u, %x, %X, %llx, %p and %%, with an optional zero flag and width (for example %08x).
/// Returns the number of characters written, not counting the zero byte. Text that does not fit is cut.
usize FormatV(char* buffer, usize size, const char* format, va_list args);

/// Formats text into buffer, as FormatV does.
usize Format(char* buffer, usize size, const char* format, ...) __attribute__((format(printf, 3, 4)));

class HvPlatform;

/// Formats one line (at most 159 characters) and writes it to the platform log.
void LogF(HvPlatform& platform, const char* format, ...) __attribute__((format(printf, 2, 3)));

}  // namespace hv
