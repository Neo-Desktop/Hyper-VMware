# SPDX-License-Identifier: AGPL-3.0-only
add_executable(hvcore_tests main.cpp test_format.cpp test_detect.cpp test_ring.cpp)
target_link_libraries(hvcore_tests PRIVATE hvcore)
target_compile_options(hvcore_tests PRIVATE -Wall -Wextra -Werror)
add_test(NAME hvcore_tests COMMAND hvcore_tests)
