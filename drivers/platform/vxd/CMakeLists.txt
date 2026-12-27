# SPDX-License-Identifier: AGPL-3.0-only
# HVBUS.VXD: the Windows 9x platform layer. clang makes COFF objects and JWlink links them into an LE VxD.

find_program(HV_JWLINK NAMES jwlink HINTS ENV JWLINK_DIR)
if(NOT HV_JWLINK)
    message(STATUS "JWlink not found: HVBUS.VXD is not built. Put jwlink on PATH or set JWLINK_DIR.")
    return()
endif()

add_library(hvbus_vxd_obj OBJECT hvbus_vxd.cpp vxd_platform.cpp)
target_include_directories(hvbus_vxd_obj PRIVATE ${CMAKE_CURRENT_SOURCE_DIR} ../../core/include)

# JWlink reads the fixed directives from hvbus.lnk and the object list from objects.lnk.
set(HV_VXD_OBJECTS $<TARGET_OBJECTS:hvbus_vxd_obj> $<TARGET_OBJECTS:hvcore>)
set(HV_VXD_OBJLIST ${CMAKE_CURRENT_BINARY_DIR}/objects.lnk)
file(GENERATE OUTPUT ${HV_VXD_OBJLIST}
     CONTENT "file \"$<JOIN:${HV_VXD_OBJECTS},\", \">\"\n")

set(HV_VXD ${CMAKE_CURRENT_BINARY_DIR}/hvbus.vxd)
add_custom_command(
    OUTPUT ${HV_VXD}
    COMMAND ${HV_JWLINK} @${CMAKE_CURRENT_SOURCE_DIR}/hvbus.lnk @${HV_VXD_OBJLIST}
    # The INF goes next to the VxD, so the build output and the CI artifact have both files.
    COMMAND ${CMAKE_COMMAND} -E copy_if_different ${CMAKE_CURRENT_SOURCE_DIR}/hvbus.inf ${CMAKE_CURRENT_BINARY_DIR}
    DEPENDS ${HV_VXD_OBJECTS} ${CMAKE_CURRENT_SOURCE_DIR}/hvbus.lnk ${CMAKE_CURRENT_SOURCE_DIR}/hvbus.inf ${HV_VXD_OBJLIST}
    WORKING_DIRECTORY ${CMAKE_CURRENT_BINARY_DIR}
    COMMENT "Linking HVBUS.VXD with JWlink"
    VERBATIM)
add_custom_target(hvbus_vxd ALL DEPENDS ${HV_VXD})
