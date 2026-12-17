#!/bin/sh
# Hyper-VMware Guest Additions for FreeBSD.
#
# FreeBSD 10.0 and later have the Hyper-V drivers (FreeBSD Integration Services) in the
# GENERIC kernel. The KVP and VSS daemons are in the base system, and devd(8) starts them
# when the host offers the service (see /etc/devd/hyperv.conf). This script makes sure that
# devd runs and that the daemons are active, and shows the status.
#
# Usage: sh install.sh [--check] [--force]

GA_ROOT=$(cd "$(dirname "$0")/.." && pwd)
. "$GA_ROOT/common.sh"

# Give success when the system runs on Hyper-V.
bsd_on_hyperv() {
    [ "$(sysctl -n kern.vm_guest 2>/dev/null)" = "hv" ]
}

# Give success when a process with the exact name runs.
# Argument 1: the process name.
bsd_running() {
    pgrep -x "$1" >/dev/null 2>&1
}

ga_parse_args "$@"
ga_require_root "$0" "$@"
ga_banner "FreeBSD"

bsd_on_hyperv
ga_require_hyperv $?

release=$(freebsd-version -k 2>/dev/null || uname -r)
major=${release%%.*}
ga_info "Release: $release"

if [ "$major" -lt 10 ] 2>/dev/null; then
    ga_fail "FreeBSD $release does not have the Hyper-V drivers in the base system."
    ga_info "Install the port emulators/hyperv-is, or upgrade to FreeBSD 10.0 or later."
    exit 3
fi

if sysctl -n dev.vmbus.0.%desc >/dev/null 2>&1; then
    ga_ok "The VMBus driver is active."
else
    ga_warn "The VMBus driver is not active. Use the GENERIC kernel, or add 'device hyperv' to your kernel configuration."
fi

for nic in $(ifconfig -l); do
    case "$nic" in
        hn*) ga_ok "Synthetic network adapter: $nic" ;;
    esac
done

if [ "$GA_CHECK" -eq 0 ]; then
    if [ "$(sysrc -n devd_enable 2>/dev/null)" = "NO" ]; then
        sysrc devd_enable=YES >/dev/null
        ga_ok "devd is enabled at startup."
    fi
    if ! bsd_running devd; then
        service devd start >/dev/null 2>&1 || ga_fail "devd did not start."
    fi
fi

status=0
for daemon in hv_kvp_daemon hv_vss_daemon; do
    if bsd_running "$daemon"; then
        ga_ok "$daemon is running."
        continue
    fi
    if [ "$GA_CHECK" -eq 0 ] && [ -x "/usr/sbin/$daemon" ]; then
        "/usr/sbin/$daemon" >/dev/null 2>&1
        sleep 1
        if bsd_running "$daemon"; then
            ga_ok "$daemon is started."
            continue
        fi
    fi
    ga_warn "$daemon is not running. The host can disable the matching integration service."
    status=1
done

echo
if [ "$status" -eq 0 ]; then
    echo "The Hyper-VMware Guest Additions are active."
else
    echo "Some services are not active. Make sure that they are enabled in the virtual machine settings on the host."
fi
exit 0
