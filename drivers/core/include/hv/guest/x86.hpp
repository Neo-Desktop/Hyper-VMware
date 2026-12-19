// SPDX-License-Identifier: AGPL-3.0-only
// x86 instructions that every guest platform layer uses. Guest builds only: host tests use a fake platform.
#pragma once

#include "hv/platform.hpp"

namespace hv::x86 {

/// Runs CPUID for one leaf, with sub-leaf 0.
inline CpuidRegs Cpuid(u32 leaf) {
    CpuidRegs r;
    __asm__ volatile("cpuid" : "=a"(r.eax), "=b"(r.ebx), "=c"(r.ecx), "=d"(r.edx) : "a"(leaf), "c"(0));
    return r;
}

/// Reads a model-specific register. Ring 0 only.
inline u64 Rdmsr(u32 msr) {
    u32 lo, hi;
    __asm__ volatile("rdmsr" : "=a"(lo), "=d"(hi) : "c"(msr));
    return (static_cast<u64>(hi) << 32) | lo;
}

/// Writes a model-specific register. Ring 0 only.
inline void Wrmsr(u32 msr, u64 value) {
    __asm__ volatile("wrmsr" : : "c"(msr), "a"(static_cast<u32>(value)), "d"(static_cast<u32>(value >> 32)));
}

/// Reads one byte from an I/O port.
inline u8 In8(u16 port) {
    u8 v;
    __asm__ volatile("inb %1, %0" : "=a"(v) : "Nd"(port));
    return v;
}

/// Writes one byte to an I/O port.
inline void Out8(u16 port, u8 value) { __asm__ volatile("outb %0, %1" : : "a"(value), "Nd"(port)); }

/// A 16550 serial port, written by polling. Hyper-V connects COM1 to a named pipe on the host, so this is the
/// first log channel on every guest, before any debugger works.
class SerialPort {
public:
    /// Makes a port object for the given base I/O address, for example 0x3F8 for COM1.
    explicit constexpr SerialPort(u16 base) : base_(base) {}

    /// Sets 115200 baud, 8 data bits, no parity and 1 stop bit, with the FIFOs on and interrupts off.
    void Init() const {
        Out8(base_ + 1, 0x00);  // Interrupts off.
        Out8(base_ + 3, 0x80);  // Divisor latch on.
        Out8(base_ + 0, 0x01);  // Divisor 1: 115200 baud.
        Out8(base_ + 1, 0x00);
        Out8(base_ + 3, 0x03);  // 8N1, divisor latch off.
        Out8(base_ + 2, 0xC7);  // FIFOs on and cleared.
        Out8(base_ + 4, 0x03);  // DTR and RTS.
    }

    /// Writes text and a CR LF line ending. Waits for the transmitter before each byte.
    void WriteLine(const char* text) const {
        for (; *text != '\0'; ++text) {
            Put(static_cast<u8>(*text));
        }
        Put('\r');
        Put('\n');
    }

private:
    /// Writes one byte. Gives up after a bounded wait, so a missing port cannot hang the guest.
    void Put(u8 c) const {
        for (u32 spin = 0; spin < 100000 && (In8(base_ + 5) & 0x20) == 0; ++spin) {
        }
        Out8(base_, c);
    }

    u16 base_;
};

/// The part of a platform layer that is the same on every x86 guest: CPUID and MSR access.
/// Each OS layer derives from this class and adds memory and logging.
class GuestPlatformBase : public HvPlatform {
public:
    /// Runs CPUID on the current processor.
    CpuidRegs Cpuid(u32 leaf) override { return x86::Cpuid(leaf); }

    /// Reads an MSR on the current processor.
    u64 ReadMsr(u32 msr) override { return Rdmsr(msr); }

    /// Writes an MSR on the current processor.
    void WriteMsr(u32 msr, u64 value) override { Wrmsr(msr, value); }

protected:
    ~GuestPlatformBase() = default;
};

/// A guest platform base that also owns COM1 as a log channel. The NT and VxD layers derive from it.
class SerialLogPlatform : public GuestPlatformBase {
public:
    /// Prepares COM1 for logging. Call once, before the first log line.
    void Init() const { com1_.Init(); }

protected:
    ~SerialLogPlatform() = default;

    /// COM1, which Hyper-V connects to a named pipe on the host.
    SerialPort com1_{0x3F8};
};

}  // namespace hv::x86
