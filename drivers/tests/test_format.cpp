// SPDX-License-Identifier: AGPL-3.0-only
#include <string>

#include "check.hpp"
#include "hv/format.hpp"

/// Formats with the guest formatter and returns the text. It is not marked as printf-like, so the tests can pass
/// the bad formats that a printf check would reject.
static std::string F(const char* fmt, ...) {
    char buf[128];
    va_list args;
    va_start(args, fmt);
    hv::FormatV(buf, sizeof buf, fmt, args);
    va_end(args);
    return buf;
}

TEST(FormatsIntegersAndStrings) {
    EXPECT(F("%u %d %d", 42u, -7, 0) == "42 -7 0");
    EXPECT(F("%x %X %08x", 0xbeefu, 0xbeefu, 0x1fu) == "beef BEEF 0000001f");
    EXPECT(F("[%s] %c %%", "hv", 'x') == "[hv] x %");
    EXPECT(F("%s", static_cast<const char*>(nullptr)) == "(null)");
    EXPECT(F("%5d|%05d", -12, -12) == "  -12|-0012");
}

TEST(Formats64BitHexWithoutDivision) {
    EXPECT(F("%llx", 0x123456789abcdef0ull) == "123456789abcdef0");
    EXPECT(F("%llx", 0xfeeull) == "fee");
    EXPECT(F("%016llx", 0x1ull) == "0000000000000001");
    EXPECT(F("%016llx", 0xfee00900ull) == "00000000fee00900");
    EXPECT(F("%llx", 0x100000000ull) == "100000000");
}

TEST(CutsTextThatDoesNotFit) {
    char buf[6];
    const auto n = hv::Format(buf, sizeof buf, "%s", "abcdefgh");
    EXPECT(n == 5);
    EXPECT_STREQ(buf, "abcde");
    char one[1] = {'z'};
    EXPECT(hv::Format(one, 1, "abc") == 0);
    EXPECT(one[0] == '\0');
}

TEST(KeepsUnknownConversions) {
    EXPECT(F("%q") == "%q");
    EXPECT(F("100%") == "100");
}
