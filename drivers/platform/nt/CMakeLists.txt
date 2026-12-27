# SPDX-License-Identifier: AGPL-3.0-only
# hvbus.sys: the NT platform layer, a legacy (non-PnP) kernel driver for NT 3.51, NT4 and Windows 2000.

# The import library for ntoskrnl.exe, made from our own list of the functions that we call.
set(NTOSKRNL_LIB ${CMAKE_CURRENT_BINARY_DIR}/libntoskrnl.a)
add_custom_command(
    OUTPUT ${NTOSKRNL_LIB}
    COMMAND ${HV_DLLTOOL} -m i386 -k -d ${CMAKE_CURRENT_SOURCE_DIR}/ntoskrnl.def -l ${NTOSKRNL_LIB}
    DEPENDS ${CMAKE_CURRENT_SOURCE_DIR}/ntoskrnl.def
    COMMENT "Making the ntoskrnl.exe import library")
add_custom_target(ntoskrnl_implib DEPENDS ${NTOSKRNL_LIB})

# The version resource: Properties > Version in Explorer shows the build ID.
set(HV_NT_RES ${CMAKE_CURRENT_BINARY_DIR}/hvbus_res.obj)
add_custom_command(
    OUTPUT ${HV_NT_RES}
    COMMAND ${HV_WINDRES} --target=pe-i386 -I ${HV_GENERATED_INCLUDE}
            -i ${CMAKE_CURRENT_SOURCE_DIR}/hvbus.rc -o ${HV_NT_RES}
    DEPENDS ${CMAKE_CURRENT_SOURCE_DIR}/hvbus.rc ${HV_GENERATED_INCLUDE}/hv/build_id.h
    COMMENT "Compiling the hvbus.sys version resource"
    VERBATIM)

add_executable(hvbus_nt hvbus_nt.cpp nt_platform.cpp ${HV_NT_RES} $<TARGET_OBJECTS:hvcore>)
add_dependencies(hvbus_nt ntoskrnl_implib)
target_include_directories(hvbus_nt PRIVATE include ${CMAKE_CURRENT_SOURCE_DIR} ../../core/include)
set_target_properties(hvbus_nt PROPERTIES OUTPUT_NAME hvbus SUFFIX .sys)
# A native-subsystem image with base relocations, loadable by NT 3.51 and later (subsystem version 3.10).
target_link_options(hvbus_nt PRIVATE
    -fuse-ld=lld -nostdlib
    -Wl,--subsystem,native:3.10
    -Wl,--entry,DriverEntry@8
    -Wl,--dynamicbase
    -Wl,--image-base,0x10000
    -Wl,--build-id=none
    -Wl,--strip-all
    # NT 3.51 to Windows 2000 reject a kernel driver whose PE checksum is 0 (STATUS_IMAGE_CHECKSUM_MISMATCH).
    -Wl,-Xlink=-release)
target_link_libraries(hvbus_nt PRIVATE ${NTOSKRNL_LIB})

# Put the INF and the service key file next to hvbus.sys, so the build output and the CI artifact have all three.
add_custom_command(TARGET hvbus_nt POST_BUILD
    COMMAND ${CMAKE_COMMAND} -E copy_if_different ${CMAKE_CURRENT_SOURCE_DIR}/hvbus.inf
            ${CMAKE_CURRENT_SOURCE_DIR}/hvbus.reg $<TARGET_FILE_DIR:hvbus_nt>
    VERBATIM)
