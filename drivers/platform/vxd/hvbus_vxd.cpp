// SPDX-License-Identifier: AGPL-3.0-only
// HVBUS.VXD for Windows 9x: the phase 0 driver. It loads, runs the read-only probe, logs, and stays loaded.
// It loads statically (device=HVBUS.VXD in SYSTEM.INI) or dynamically (VXDLDR).
#include "hv/build_id.h"
#include "hv/spike.hpp"
#include "vmm.h"
#include "vxd_platform.hpp"

// The C symbol prefix of the target: "_" on i386 Windows. The naked control procedure calls C functions by name.
#define HV_STR2(x) #x
#define HV_STR(x) HV_STR2(x)
#define HV_CSYM(name) HV_STR(__USER_LABEL_PREFIX__) #name

namespace {

constinit hv::vxd::VxdPlatform g_platform;

}  // namespace

/// Runs the probe once. The control procedure calls it for Device_Init or Sys_Dynamic_Device_Init.
extern "C" __attribute__((used)) void HvbusDeviceInit() {
    g_platform.Init();
    g_platform.LogLine("hvbus: build " HV_BUILD_ID);
    hv::RunProbe(g_platform, "Windows 9x");
}

/// Logs the unload of the dynamic VxD, so the test shows the full load and unload cycle.
extern "C" __attribute__((used)) void HvbusDeviceExit() { g_platform.LogLine("hvbus: unload"); }

/// The control procedure. The VMM calls it with the message in EAX. It keeps all registers, because the VMM
/// register rules differ per message, and it clears the carry flag, which tells the VMM that the message succeeded.
extern "C" __attribute__((naked)) void HvbusControl() {
    __asm__ volatile(
        "cmpl $0x01, %eax\n\t"  // Device_Init
        "je 1f\n\t"
        "cmpl $0x1B, %eax\n\t"  // Sys_Dynamic_Device_Init
        "je 1f\n\t"
        "cmpl $0x1C, %eax\n\t"  // Sys_Dynamic_Device_Exit
        "je 2f\n\t"
        "clc\n\t"
        "ret\n"
        "1:\n\t"
        "pushal\n\t"
        "cld\n\t"
        "call " HV_CSYM(HvbusDeviceInit) "\n\t"
        "popal\n\t"
        "clc\n\t"
        "ret\n"
        "2:\n\t"
        "pushal\n\t"
        "cld\n\t"
        "call " HV_CSYM(HvbusDeviceExit) "\n\t"
        "popal\n\t"
        "clc\n\t"
        "ret");
}

static_assert(hv::vxd::kDeviceInit == 0x01 && hv::vxd::kSysDynamicDeviceInit == 0x1B &&
                  hv::vxd::kSysDynamicDeviceExit == 0x1C,
              "the control procedure compares these values");

/// The Device Descriptor Block. The linker exports it as ordinal 1 with the name HVBUS_DDB.
extern "C" constinit hv::vxd::Ddb HVBUS_DDB = {
    .next = 0,
    .sdkVersion = hv::vxd::kDdbSdkVersion4,
    .requiredDeviceNumber = 0,
    .majorVersion = 0,
    .minorVersion = 1,
    .flags = 0,
    .name = {'H', 'V', 'B', 'U', 'S', ' ', ' ', ' '},
    .initOrder = hv::vxd::kUndefinedInitOrder,
    .controlProc = HvbusControl,
    .v86ApiProc = 0,
    .pmApiProc = 0,
    .v86ApiCsIp = 0,
    .pmApiCsIp = 0,
    .referenceData = 0,
    .serviceTable = 0,
    .serviceTableSize = 0,
    .win32ServiceTable = 0,
    .prev = hv::vxd::Marker('P', 'r', 'e', 'v'),
    .size = sizeof(hv::vxd::Ddb),
    .reserved1 = hv::vxd::Marker('R', 's', 'v', '1'),
    .reserved2 = hv::vxd::Marker('R', 's', 'v', '2'),
    .reserved3 = hv::vxd::Marker('R', 's', 'v', '3'),
};
