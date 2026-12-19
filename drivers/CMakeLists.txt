# SPDX-License-Identifier: AGPL-3.0-only
# Hyper-V guest drivers for MS-DOS, Windows 3.x to 2000 and NT 3.51. See docs/DRIVERS.md.
cmake_minimum_required(VERSION 3.20)
project(hvdrivers LANGUAGES C CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

# HV_GUEST is set by a guest toolchain file (cmake/toolchains/). Without it, this is a host build for tests.
option(HV_GUEST "Build guest drivers instead of host tests" OFF)

# The portable core. It has no OS calls: everything goes through hv::HvPlatform.
set(HV_CORE_SOURCES
    core/src/format.cpp
    core/src/hyperv_detect.cpp
    core/src/spike.cpp
)

if(HV_GUEST)
    add_library(hvcore OBJECT ${HV_CORE_SOURCES} core/src/runtime.cpp)
    target_include_directories(hvcore PUBLIC core/include)
    add_subdirectory(platform/nt)
    add_subdirectory(platform/vxd)
    add_subdirectory(cd)
else()
    add_library(hvcore STATIC ${HV_CORE_SOURCES})
    target_include_directories(hvcore PUBLIC core/include)
    target_compile_options(hvcore PRIVATE -Wall -Wextra -Werror)
    enable_testing()
    add_subdirectory(tests)
    add_subdirectory(bench)
endif()
