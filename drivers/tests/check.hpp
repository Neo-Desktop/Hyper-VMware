// SPDX-License-Identifier: AGPL-3.0-only
// A minimal test harness for the host tests. The tests need no download, so they also build offline.
#pragma once

#include <cstdio>
#include <cstring>
#include <functional>
#include <vector>

namespace check {

/// One registered test case.
struct Case {
    const char* name;
    std::function<void()> body;
};

/// Returns the list of all test cases in this executable.
inline std::vector<Case>& Registry() {
    static std::vector<Case> cases;
    return cases;
}

/// Returns the failure counter of the running test.
inline int& Failures() {
    static int failures = 0;
    return failures;
}

/// Adds a test case to the registry at static initialization time.
struct Register {
    /// Registers body under name.
    Register(const char* name, std::function<void()> body) { Registry().push_back({name, std::move(body)}); }
};

/// Records a failed expectation with its location.
inline void Fail(const char* file, int line, const char* expr) {
    std::printf("  FAIL %s:%d: %s\n", file, line, expr);
    ++Failures();
}

/// Runs every registered test and returns the process exit code: 0 when all pass.
inline int RunAll() {
    int failedCases = 0;
    for (const Case& c : Registry()) {
        const int before = Failures();
        c.body();
        const bool ok = Failures() == before;
        failedCases += ok ? 0 : 1;
        std::printf("%s %s\n", ok ? "PASS" : "FAIL", c.name);
    }
    std::printf("%zu tests, %d failed\n", Registry().size(), failedCases);
    return failedCases == 0 ? 0 : 1;
}

}  // namespace check

#define CHECK_CONCAT2(a, b) a##b
#define CHECK_CONCAT(a, b) CHECK_CONCAT2(a, b)
#define TEST(name)                                                                     \
    static void name();                                                                \
    static check::Register CHECK_CONCAT(reg_, name)(#name, name);                      \
    static void name()
#define EXPECT(expr) ((expr) ? (void)0 : check::Fail(__FILE__, __LINE__, #expr))
#define EXPECT_STREQ(a, b) EXPECT(std::strcmp((a), (b)) == 0)
