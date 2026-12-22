// SPDX-License-Identifier: AGPL-3.0-only
// hvbus.sys for NT: the phase 0 driver. It loads, runs the read-only probe, logs, and stays loaded until unload.
#include "hv/build_id.h"
#include "hv/spike.hpp"
#include "nt_platform.hpp"
#include "ntmin.h"

namespace {

constinit hv::nt::NtPlatform g_platform;

/// Logs the unload, so the test shows the full load and unload cycle.
void NTAPI HvbusUnload(DRIVER_OBJECT*) { g_platform.LogLine("hvbus: unload"); }

}  // namespace

/// The driver entry point that the NT I/O manager calls once at load time.
extern "C" NTSTATUS NTAPI DriverEntry(DRIVER_OBJECT* driver, UNICODE_STRING*) {
    g_platform.Init();
    g_platform.LogLine("hvbus: build " HV_BUILD_ID);
    hv::RunProbe(g_platform, "NT");
    driver->DriverUnload = HvbusUnload;
    return STATUS_SUCCESS;
}
