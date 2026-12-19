# SPDX-License-Identifier: AGPL-3.0-only
# hvdrivers.iso: a test disc with the guest drivers and their INF files. xorriso writes the image.
# Layout: README.TXT, NT\ (HVBUS.SYS, HVBUS.INF, HVBUS.REG) and WIN9X\ (HVBUS.VXD, HVBUS.INF).

find_program(HV_XORRISO NAMES xorriso)
if(NOT HV_XORRISO)
    message(STATUS "xorriso not found: hvdrivers.iso is not built.")
    return()
endif()

set(HV_CD_ROOT ${CMAKE_CURRENT_BINARY_DIR}/root)
set(HV_CD_ISO ${CMAKE_CURRENT_BINARY_DIR}/hvdrivers.iso)
set(HV_NT_DIR ${PROJECT_SOURCE_DIR}/platform/nt)
set(HV_VXD_DIR ${PROJECT_SOURCE_DIR}/platform/vxd)

# Each entry is "source|path on the disc". Names are upper case 8.3, so ISO 9660 level 1 keeps them as they are.
set(HV_CD_FILES
    "${CMAKE_CURRENT_SOURCE_DIR}/README.TXT|README.TXT"
    "$<TARGET_FILE:hvbus_nt>|NT/HVBUS.SYS"
    "${HV_NT_DIR}/hvbus.inf|NT/HVBUS.INF"
    "${HV_NT_DIR}/hvbus.reg|NT/HVBUS.REG")
set(HV_CD_DEPENDS hvbus_nt)
if(TARGET hvbus_vxd)
    list(APPEND HV_CD_FILES
        "${PROJECT_BINARY_DIR}/platform/vxd/hvbus.vxd|WIN9X/HVBUS.VXD"
        "${HV_VXD_DIR}/hvbus.inf|WIN9X/HVBUS.INF")
    list(APPEND HV_CD_DEPENDS hvbus_vxd)
else()
    message(STATUS "hvdrivers.iso has no WIN9X folder, because HVBUS.VXD is not built.")
endif()

set(HV_CD_COMMANDS COMMAND ${CMAKE_COMMAND} -E rm -rf ${HV_CD_ROOT})
set(HV_CD_SOURCES)
foreach(entry IN LISTS HV_CD_FILES)
    string(REPLACE "|" ";" pair "${entry}")
    list(GET pair 0 src)
    list(GET pair 1 dst)
    list(APPEND HV_CD_COMMANDS COMMAND ${CMAKE_COMMAND} -E copy ${src} ${HV_CD_ROOT}/${dst})
    list(APPEND HV_CD_SOURCES ${src})
endforeach()

add_custom_command(
    OUTPUT ${HV_CD_ISO}
    ${HV_CD_COMMANDS}
    COMMAND ${HV_XORRISO} -as mkisofs -quiet -iso-level 1 -J -V HVDRIVERS -o ${HV_CD_ISO} ${HV_CD_ROOT}
    DEPENDS ${HV_CD_DEPENDS} ${HV_CD_SOURCES}
    COMMENT "Writing hvdrivers.iso"
    VERBATIM)
add_custom_target(hvdrivers_iso ALL DEPENDS ${HV_CD_ISO})
