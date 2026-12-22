// SPDX-License-Identifier: AGPL-3.0-only
// The VMBus ring buffer: one direction of one channel.
//
// Layout: a 4 KB header page, then the data area. The data area holds packets. Each packet is a
// descriptor, a payload padded to 8 bytes, and an 8-byte trailer. The trailer holds the write index
// before the packet, in its upper 32 bits. The writer never fills the ring completely, so equal read
// and write indexes always mean "empty".
//
// 32-bit guests cannot always map the data area twice, so these classes copy across the wrap point.
// They are plain classes with inline functions: the packet path has no virtual calls.
#pragma once

#include "hv/types.hpp"

namespace hv {

/// The ring header page that the guest and the host share.
struct RingHeader {
    volatile u32 writeIndex;      ///< Byte offset where the writer puts the next packet.
    volatile u32 readIndex;       ///< Byte offset where the reader takes the next packet.
    volatile u32 interruptMask;   ///< Set by the reader when it polls and needs no signal.
    volatile u32 pendingSendSize; ///< Set by a blocked writer: the free bytes that it waits for.
    u32 reserved[12];
    u32 featureBits;              ///< Bit 0: the reader supports pendingSendSize.
    u8 padding[4096 - 17 * 4];
};
static_assert(sizeof(RingHeader) == 4096, "the ring header must be one 4 KB page");

/// The descriptor at the start of each packet.
struct PacketDescriptor {
    u16 type;         ///< The packet type, for example kPacketInband.
    u16 offset8;      ///< The descriptor length (and payload offset) in units of 8 bytes.
    u16 length8;      ///< The packet length without the trailer, in units of 8 bytes.
    u16 flags;        ///< kFlagCompletionRequested or zero.
    u64 transactionId;
};
static_assert(sizeof(PacketDescriptor) == 16, "the packet descriptor must be 16 bytes");

inline constexpr u16 kPacketInband = 6;
inline constexpr u16 kPacketCompletion = 11;
inline constexpr u16 kFlagCompletionRequested = 1;
inline constexpr u32 kTrailerBytes = 8;

/// Rounds n up to a multiple of 8.
constexpr u32 Align8(u32 n) { return (n + 7u) & ~7u; }

/// A view of one ring in memory: the header and the data area.
class RingView {
public:
    /// Makes a view of a ring whose data area is dataBytes long and follows the header.
    RingView(RingHeader* header, u8* data, u32 dataBytes) : header_(header), data_(data), size_(dataBytes) {}

    /// Returns the bytes that a reader can read now.
    u32 BytesToRead() const {
        const u32 w = header_->writeIndex, r = header_->readIndex;
        return w >= r ? w - r : size_ - r + w;
    }

    /// Returns the bytes that a writer can write now. The writer must leave at least one byte free.
    u32 BytesToWrite() const { return size_ - BytesToRead(); }

protected:
    /// Copies bytes into the data area at offset, across the wrap point. Returns the new offset.
    u32 CopyIn(u32 offset, const void* src, u32 bytes) {
        const u8* s = static_cast<const u8*>(src);
        const u32 first = bytes < size_ - offset ? bytes : size_ - offset;
        __builtin_memcpy(data_ + offset, s, first);
        __builtin_memcpy(data_, s + first, bytes - first);
        offset += bytes;
        return offset >= size_ ? offset - size_ : offset;
    }

    /// Copies bytes out of the data area at offset, across the wrap point. Returns the new offset.
    u32 CopyOut(u32 offset, void* dst, u32 bytes) const {
        u8* d = static_cast<u8*>(dst);
        const u32 first = bytes < size_ - offset ? bytes : size_ - offset;
        __builtin_memcpy(d, data_ + offset, first);
        __builtin_memcpy(d + first, data_, bytes - first);
        offset += bytes;
        return offset >= size_ ? offset - size_ : offset;
    }

    /// Makes the packet bytes visible before the index that publishes them. Free on x86 (a compiler barrier).
    static void ReleaseFence() { __atomic_thread_fence(__ATOMIC_RELEASE); }

    /// Makes the packet bytes readable only after the index that published them. Free on x86.
    static void AcquireFence() { __atomic_thread_fence(__ATOMIC_ACQUIRE); }

    /// Orders an index store before a later load of the other index (MFENCE on x86). The writer needs it once per
    /// packet to decide on the signal; without it, both sides could miss the empty-to-non-empty change.
    static void FullFence() { __atomic_thread_fence(__ATOMIC_SEQ_CST); }

    RingHeader* header_;
    u8* data_;
    u32 size_;
};

/// The result of one write.
enum class WriteResult : u8 {
    kOkNoSignal,   ///< Written. The reader was already busy, so no signal is needed.
    kOkSignal,     ///< Written into an empty ring. Signal the host with HvSignalEvent.
    kFull,         ///< Not written. Not enough free space.
};

/// Writes packets into the outbound ring of a channel.
class RingWriter : public RingView {
public:
    using RingView::RingView;

    /// Writes one in-band packet that holds payload. Signals are needed only when the ring was empty
    /// and the reader has not masked interrupts.
    WriteResult WriteInband(const void* payload, u32 payloadBytes, u64 transactionId, u16 flags) {
        const u32 packetBytes = sizeof(PacketDescriptor) + Align8(payloadBytes);
        const u32 total = packetBytes + kTrailerBytes;
        if (total >= BytesToWrite()) {
            return WriteResult::kFull;
        }
        const u32 start = header_->writeIndex;
        PacketDescriptor d{kPacketInband, sizeof(PacketDescriptor) / 8, static_cast<u16>(packetBytes / 8), flags,
                           transactionId};
        u32 at = CopyIn(start, &d, sizeof d);
        at = CopyIn(at, payload, payloadBytes);
        const u64 zero = 0;
        at = CopyIn(at, &zero, Align8(payloadBytes) - payloadBytes);
        const u64 trailer = static_cast<u64>(start) << 32;
        at = CopyIn(at, &trailer, kTrailerBytes);
        ReleaseFence();
        header_->writeIndex = at;
        FullFence();
        if (header_->interruptMask != 0) {
            return WriteResult::kOkNoSignal;
        }
        return header_->readIndex == start ? WriteResult::kOkSignal : WriteResult::kOkNoSignal;
    }
};

/// Reads packets from the inbound ring of a channel.
class RingReader : public RingView {
public:
    using RingView::RingView;

    /// Reads the descriptor of the next packet without taking it. Returns false when the ring is empty.
    bool Peek(PacketDescriptor& d) const {
        if (BytesToRead() < sizeof(PacketDescriptor) + kTrailerBytes) {
            return false;
        }
        AcquireFence();
        CopyOut(header_->readIndex, &d, sizeof d);
        return true;
    }

    /// Takes the next packet and copies up to bufferBytes of its payload into buffer.
    /// Returns the payload length (which can be more than bufferBytes), or -1 when the ring is empty.
    i32 Read(PacketDescriptor& d, void* buffer, u32 bufferBytes) {
        if (!Peek(d)) {
            return -1;
        }
        const u32 start = header_->readIndex;
        const u32 headerBytes = static_cast<u32>(d.offset8) * 8;
        const u32 packetBytes = static_cast<u32>(d.length8) * 8;
        const u32 payloadBytes = packetBytes - headerBytes;
        u32 at = start + headerBytes;
        at = at >= size_ ? at - size_ : at;
        CopyOut(at, buffer, payloadBytes < bufferBytes ? payloadBytes : bufferBytes);
        u32 next = start + packetBytes + kTrailerBytes;
        next = next >= size_ ? next - size_ : next;
        ReleaseFence();
        header_->readIndex = next;
        return static_cast<i32>(payloadBytes);
    }
};

}  // namespace hv
