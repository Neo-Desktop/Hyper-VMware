# SPDX-License-Identifier: AGPL-3.0-only
# Benchmarks run outside CI. They are built with the host preset so that they always compile.
add_executable(ring_bench ring_bench.cpp)
target_link_libraries(ring_bench PRIVATE hvcore)
target_compile_options(ring_bench PRIVATE -O2 -Wall -Wextra -Werror)
