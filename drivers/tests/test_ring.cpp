// SPDX-License-Identifier: AGPL-3.0-only
#include <cstdint>
#include <deque>
#include <random>
#include <vector>

#include "check.hpp"
#include "hv/ring.hpp"

namespace {

/// A ring in host memory with one writer and one reader over the same pages.
struct TestRing {
    explicit TestRing(hv::u32 dataBytes) : header(new hv::RingHeader{}), data(dataBytes, 0xCC) {}
    ~TestRing() { delete header; }
    hv::RingWriter Writer() { return {header, data.data(), static_cast<hv::u32>(data.size())}; }
    hv::RingReader Reader() { return {header, data.data(), static_cast<hv::u32>(data.size())}; }
    hv::RingHeader* header;
    std::vector<hv::u8> data;
};

/// Makes a payload of n bytes whose content depends on seed.
std::vector<hv::u8> Payload(hv::u32 n, hv::u32 seed) {
    std::vector<hv::u8> p(n);
    for (hv::u32 i = 0; i < n; ++i) {
        p[i] = static_cast<hv::u8>(seed * 31 + i);
    }
    return p;
}

}  // namespace

TEST(RoundTripsOnePacket) {
    TestRing ring(4096);
    auto w = ring.Writer();
    auto r = ring.Reader();
    const auto payload = Payload(13, 1);
    EXPECT(w.WriteInband(payload.data(), 13, 77, hv::kFlagCompletionRequested) == hv::WriteResult::kOkSignal);
    // 16-byte descriptor + 16 bytes of padded payload + 8-byte trailer.
    EXPECT(r.BytesToRead() == 40);
    hv::PacketDescriptor d;
    std::vector<hv::u8> out(64);
    EXPECT(r.Read(d, out.data(), 64) == 16);
    EXPECT(d.type == hv::kPacketInband && d.transactionId == 77 && d.flags == 1);
    EXPECT(std::equal(payload.begin(), payload.end(), out.begin()));
    EXPECT(r.BytesToRead() == 0);
    EXPECT(ring.header->readIndex == 40);
}

TEST(SignalsOnlyWhenTheRingWasEmpty) {
    TestRing ring(4096);
    auto w = ring.Writer();
    const auto p = Payload(8, 2);
    EXPECT(w.WriteInband(p.data(), 8, 1, 0) == hv::WriteResult::kOkSignal);
    EXPECT(w.WriteInband(p.data(), 8, 2, 0) == hv::WriteResult::kOkNoSignal);
    auto r = ring.Reader();
    hv::PacketDescriptor d;
    hv::u8 buf[8];
    r.Read(d, buf, 8);
    r.Read(d, buf, 8);
    ring.header->interruptMask = 1;  // The host polls: no signal even into an empty ring.
    EXPECT(w.WriteInband(p.data(), 8, 3, 0) == hv::WriteResult::kOkNoSignal);
}

TEST(NeverFillsTheRingCompletely) {
    TestRing ring(256);
    auto w = ring.Writer();
    const auto p = Payload(40, 3);  // 16 + 40 + 8 = 64 bytes per packet.
    EXPECT(w.WriteInband(p.data(), 40, 1, 0) != hv::WriteResult::kFull);
    EXPECT(w.WriteInband(p.data(), 40, 2, 0) != hv::WriteResult::kFull);
    EXPECT(w.WriteInband(p.data(), 40, 3, 0) != hv::WriteResult::kFull);
    EXPECT(w.WriteInband(p.data(), 40, 4, 0) == hv::WriteResult::kFull);  // 256 bytes would fill it.
    EXPECT(w.BytesToWrite() == 64);
}

TEST(WritesTrailerWithPreviousWriteIndex) {
    TestRing ring(4096);
    auto w = ring.Writer();
    const auto p = Payload(8, 4);
    w.WriteInband(p.data(), 8, 1, 0);
    w.WriteInband(p.data(), 8, 2, 0);
    hv::u64 trailer;
    std::memcpy(&trailer, ring.data.data() + 32 + 24, 8);
    EXPECT(trailer == (hv::u64{32} << 32));
}

TEST(WrapsPacketsAcrossTheEnd) {
    TestRing ring(512);
    auto w = ring.Writer();
    auto r = ring.Reader();
    std::vector<hv::u8> out(512);
    hv::PacketDescriptor d;
    // Packets of varying size walk the indexes around the ring many times.
    for (hv::u32 i = 0; i < 1000; ++i) {
        const hv::u32 n = 1 + (i * 37) % 200;
        const auto p = Payload(n, i);
        EXPECT(w.WriteInband(p.data(), n, i, 0) != hv::WriteResult::kFull);
        EXPECT(r.Read(d, out.data(), static_cast<hv::u32>(out.size())) == static_cast<hv::i32>(hv::Align8(n)));
        EXPECT(d.transactionId == i);
        EXPECT(std::equal(p.begin(), p.end(), out.begin()));
    }
}

TEST(MatchesAQueueModelUnderRandomTraffic) {
    TestRing ring(1024);
    auto w = ring.Writer();
    auto r = ring.Reader();
    std::mt19937 rng(12345);
    std::deque<std::vector<hv::u8>> model;
    std::vector<hv::u8> out(1024);
    hv::u64 id = 0;
    for (int step = 0; step < 20000; ++step) {
        if (rng() % 2 == 0) {
            const hv::u32 n = rng() % 300;
            auto p = Payload(n, static_cast<hv::u32>(id));
            const bool fits = 16 + hv::Align8(n) + 8 < w.BytesToWrite();
            const auto res = w.WriteInband(p.data(), n, id++, 0);
            EXPECT((res != hv::WriteResult::kFull) == fits);
            if (fits) {
                model.push_back(std::move(p));
            }
        } else {
            hv::PacketDescriptor d;
            const auto got = r.Read(d, out.data(), static_cast<hv::u32>(out.size()));
            if (model.empty()) {
                EXPECT(got == -1);
            } else {
                const auto& want = model.front();
                EXPECT(got == static_cast<hv::i32>(hv::Align8(static_cast<hv::u32>(want.size()))));
                EXPECT(std::equal(want.begin(), want.end(), out.begin()));
                model.pop_front();
            }
        }
    }
}

TEST(ReadCutsPayloadToTheBuffer) {
    TestRing ring(4096);
    auto w = ring.Writer();
    auto r = ring.Reader();
    const auto p = Payload(100, 9);
    w.WriteInband(p.data(), 100, 5, 0);
    hv::PacketDescriptor d;
    hv::u8 small[10] = {};
    EXPECT(r.Read(d, small, 10) == 104);  // Reports the full (padded) length.
    EXPECT(std::equal(p.begin(), p.begin() + 10, small));
    EXPECT(r.BytesToRead() == 0);  // The packet is taken, not left half read.
}
