#!/bin/sh
# Hyper-VMware Guest Additions for Solaris and illumos.
#
# Microsoft does not supply integration services for Solaris. Some illumos distributions
# include Hyper-V drivers that come from FreeBSD. This script shows which drivers the
# system has. It does not change the system.
#
# Usage: sh install.sh [--check] [--force]

GA_ROOT=$(cd "$(dirname "$0")/.." && pwd)
. "$GA_ROOT/common.sh"

ga_parse_args "$@"
ga_banner "Solaris and illumos"

ga_info "Release: $(uname -sr) ($(uname -v))"

drivers=$(modinfo 2>/dev/null | awk 'tolower($0) ~ /hyper-v|vmbus|hv_/ { print $6 }' | sort -u | tr '\n' ' ')
if [ -n "$drivers" ]; then
    ga_ok "Hyper-V drivers are loaded: $drivers"
    echo
    echo "This system has its Hyper-V drivers in the kernel. Nothing to install."
    exit 0
fi

ga_warn "No Hyper-V drivers are loaded."
echo
echo "Hyper-V does not supply integration services for this system. Use a"
echo "Generation 1 virtual machine with a legacy network adapter and an IDE disk."
exit 3
