// SPDX-License-Identifier: AGPL-3.0-only
// Runtime support for guest builds. Guest drivers link no C or C++ runtime, but the compiler can still emit
// calls to these functions. Host builds do not compile this file.
#include "hv/types.hpp"

extern "C" {

/// Copies bytes between buffers that do not overlap. The compiler emits calls to this function.
/// REP MOVSB is fast on the CPUs that run Hyper-V (enhanced REP MOVSB), and a C loop here could be turned back
/// into a call to memcpy by the optimizer.
void* memcpy(void* dst, const void* src, hv::usize n) {
    void* d = dst;
    __asm__ volatile("cld; rep movsb" : "+D"(d), "+S"(src), "+c"(n) : : "memory");
    return dst;
}

/// Fills bytes with one value. The compiler emits calls to this function.
void* memset(void* dst, int value, hv::usize n) {
    void* d = dst;
    __asm__ volatile("cld; rep stosb" : "+D"(d), "+c"(n) : "a"(value) : "memory");
    return dst;
}

/// Copies bytes between buffers that can overlap. The compiler emits calls to this function.
void* memmove(void* dst, const void* src, hv::usize n) {
    if (dst <= src || static_cast<hv::u8*>(dst) >= static_cast<const hv::u8*>(src) + n) {
        return memcpy(dst, src, n);
    }
    void* d = static_cast<hv::u8*>(dst) + n - 1;
    const void* s = static_cast<const hv::u8*>(src) + n - 1;
    __asm__ volatile("std; rep movsb; cld" : "+D"(d), "+S"(s), "+c"(n) : : "memory");
    return dst;
}

/// Stops the machine when a pure virtual function is called. This is a bug in the driver.
void __cxa_pure_virtual() {
    for (;;) {
        __asm__ volatile("cli; hlt");
    }
}

}  // extern "C"
