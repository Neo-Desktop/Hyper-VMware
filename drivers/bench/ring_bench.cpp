// SPDX-License-Identifier: AGPL-3.0-only
// Synthetic workload for the VMBus ring buffer: write and read packets of fixed sizes and report the cost per
// packet. Run it outside CI: build/host/bench/ring_bench
#include <chrono>
#include <cstdio>
#include <vector>

#include "hv/ring.hpp"

namespace {

/// Writes and reads count packets of payloadBytes through a ring of ringBytes. Returns nanoseconds per packet.
double Run(hv::u32 ringBytes, hv::u32 payloadBytes, hv::u32 count) {
    hv::RingHeader header{};
    std::vector<hv::u8> data(ringBytes);
    hv::RingWriter w(&header, data.data(), ringBytes);
    hv::RingReader r(&header, data.data(), ringBytes);
    std::vector<hv::u8> payload(payloadBytes, 0x5A), out(payloadBytes + 8);
    hv::PacketDescriptor d;
    volatile hv::u64 sink = 0;

    const auto start = std::chrono::steady_clock::now();
    for (hv::u32 i = 0; i < count; ++i) {
        // Keep the ring half full, as a busy channel is, so that the indexes wrap often.
        while (w.WriteInband(payload.data(), payloadBytes, i, 0) == hv::WriteResult::kFull) {
            r.Read(d, out.data(), static_cast<hv::u32>(out.size()));
            sink = sink + d.transactionId;
        }
        if (r.BytesToRead() > ringBytes / 2) {
            r.Read(d, out.data(), static_cast<hv::u32>(out.size()));
            sink = sink + d.transactionId;
        }
    }
    const auto ns = std::chrono::duration<double, std::nano>(std::chrono::steady_clock::now() - start).count();
    return ns / count;
}

}  // namespace

/// Prints the cost per packet and the throughput for typical packet sizes (control, small, Ethernet, page).
int main() {
    const hv::u32 ringBytes = 256 * 1024;  // The netvsc default ring size in Linux and FreeBSD guests.
    std::printf("%10s %12s %12s\n", "payload", "ns/packet", "MB/s");
    for (hv::u32 size : {64u, 512u, 1514u, 4096u, 16384u}) {
        Run(ringBytes, size, 20000);  // Warm-up.
        const double ns = Run(ringBytes, size, 400000);
        std::printf("%10u %12.1f %12.0f\n", size, ns, size / ns * 1e3);
    }
    return 0;
}
