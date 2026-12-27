// SPDX-License-Identifier: AGPL-3.0-only
#include "hv/format.hpp"

#include "hv/platform.hpp"

namespace hv {
namespace {

/// Collects characters into a fixed buffer and drops the ones that do not fit.
class Out {
public:
    /// Makes an output over buffer. One byte stays free for the zero byte.
    Out(char* buffer, usize size) : buf_(buffer), size_(size), cap_(size ? size - 1 : 0) {}

    /// Appends one character, or drops it when the buffer is full.
    void Put(char c) {
        if (len_ < cap_) {
            buf_[len_] = c;
        }
        ++len_;
    }

    /// Writes the zero byte and returns the number of characters kept.
    usize Finish() {
        const usize kept = len_ < cap_ ? len_ : cap_;
        if (buf_ != nullptr && size_ > 0) {
            buf_[kept] = '\0';
        }
        return kept;
    }

private:
    char* buf_;
    usize size_;
    usize cap_;
    usize len_ = 0;
};

/// Writes an unsigned 32-bit value in the given base, padded to width with pad. A non-zero sign character goes
/// before zero padding and after space padding, as printf does.
void PutUnsigned(Out& out, u32 value, u32 base, bool upper, u32 width, char pad, char sign = 0) {
    const char* digits = upper ? "0123456789ABCDEF" : "0123456789abcdef";
    char tmp[10];
    u32 n = 0;
    do {
        tmp[n++] = digits[value % base];
        value /= base;
    } while (value != 0);
    const u32 used = n + (sign ? 1 : 0);
    if (sign && pad == '0') {
        out.Put(sign);
    }
    for (u32 i = used; i < width; ++i) {
        out.Put(pad);
    }
    if (sign && pad != '0') {
        out.Put(sign);
    }
    while (n > 0) {
        out.Put(tmp[--n]);
    }
}

/// Writes an unsigned 64-bit value in hexadecimal, padded to width. Uses shifts only, so i386 code needs no
/// 64-bit division helper.
void PutHex64(Out& out, u64 value, bool upper, u32 width, char pad) {
    const u32 high = static_cast<u32>(value >> 32);
    if (high == 0) {
        PutUnsigned(out, static_cast<u32>(value), 16, upper, width, pad);
        return;
    }
    u32 highDigits = 0;
    for (u32 h = high; h != 0; h >>= 4) {
        ++highDigits;
    }
    const u32 highWidth = width > 8 ? width - 8 : 0;
    PutUnsigned(out, high, 16, upper, highWidth > highDigits ? highWidth : highDigits, pad);
    PutUnsigned(out, static_cast<u32>(value), 16, upper, 8, '0');
}

}  // namespace

usize FormatV(char* buffer, usize size, const char* format, va_list args) {
    Out out(buffer, size);
    for (const char* p = format; *p != '\0'; ++p) {
        if (*p != '%') {
            out.Put(*p);
            continue;
        }
        ++p;
        char pad = ' ';
        if (*p == '0') {
            pad = '0';
            ++p;
        }
        u32 width = 0;
        while (*p >= '0' && *p <= '9') {
            width = width * 10 + static_cast<u32>(*p - '0');
            ++p;
        }
        bool isLong = false;
        if (p[0] == 'l' && p[1] == 'l') {
            isLong = true;
            p += 2;
        }
        switch (*p) {
            case 's': {
                const char* s = va_arg(args, const char*);
                for (s = s ? s : "(null)"; *s != '\0'; ++s) {
                    out.Put(*s);
                }
                break;
            }
            case 'c':
                out.Put(static_cast<char>(va_arg(args, int)));
                break;
            case 'd': {
                const i32 v = va_arg(args, i32);
                if (v < 0) {
                    PutUnsigned(out, 0u - static_cast<u32>(v), 10, false, width, pad, '-');
                } else {
                    PutUnsigned(out, static_cast<u32>(v), 10, false, width, pad);
                }
                break;
            }
            case 'u':
                PutUnsigned(out, va_arg(args, u32), 10, false, width, pad);
                break;
            case 'x':
            case 'X':
                if (isLong) {
                    PutHex64(out, va_arg(args, u64), *p == 'X', width, pad);
                } else {
                    PutUnsigned(out, va_arg(args, u32), 16, *p == 'X', width, pad);
                }
                break;
            case 'p':
                out.Put('0');
                out.Put('x');
                PutHex64(out, reinterpret_cast<__UINTPTR_TYPE__>(va_arg(args, void*)), false, sizeof(void*) * 2, '0');
                break;
            case '%':
                out.Put('%');
                break;
            case '\0':
                --p;  // A lone '%' at the end: stop at the zero byte.
                break;
            default:
                out.Put('%');
                out.Put(*p);
                break;
        }
    }
    return out.Finish();
}

usize Format(char* buffer, usize size, const char* format, ...) {
    va_list args;
    va_start(args, format);
    const usize n = FormatV(buffer, size, format, args);
    va_end(args);
    return n;
}

void LogF(HvPlatform& platform, const char* format, ...) {
    char line[160];
    va_list args;
    va_start(args, format);
    FormatV(line, sizeof line, format, args);
    va_end(args);
    platform.LogLine(line);
}

}  // namespace hv
