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
    # The build ID goes into each driver's log and the NT version resource, so a test shows which build ran.
    # CI sets HV_BUILD_NUMBER to the run number. The commit comes from git at configure time.
    set(HV_BUILD_NUMBER "$ENV{HV_BUILD_NUMBER}")
    if(HV_BUILD_NUMBER STREQUAL "")
        set(HV_BUILD_NUMBER 0)
    endif()
    execute_process(COMMAND git rev-parse --short=7 HEAD WORKING_DIRECTORY ${PROJECT_SOURCE_DIR}
                    OUTPUT_VARIABLE HV_COMMIT OUTPUT_STRIP_TRAILING_WHITESPACE ERROR_QUIET)
    if(HV_COMMIT STREQUAL "" AND NOT "$ENV{GITHUB_SHA}" STREQUAL "")
        # CI checkouts in a container without git have no .git folder.
        string(SUBSTRING "$ENV{GITHUB_SHA}" 0 7 HV_COMMIT)
    endif()
    if(HV_COMMIT STREQUAL "")
        set(HV_COMMIT unknown)
    endif()
    set(HV_VERSION_MAJOR 0)
    set(HV_VERSION_MINOR 1)
    set(HV_BUILD_ID "${HV_VERSION_MAJOR}.${HV_VERSION_MINOR}.${HV_BUILD_NUMBER} (${HV_COMMIT})")
    message(STATUS "Guest driver build ID: ${HV_BUILD_ID}")
    set(HV_GENERATED_INCLUDE ${PROJECT_BINARY_DIR}/generated)
    configure_file(cmake/templates/build_id.h.in ${HV_GENERATED_INCLUDE}/hv/build_id.h @ONLY)
    include_directories(${HV_GENERATED_INCLUDE})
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
