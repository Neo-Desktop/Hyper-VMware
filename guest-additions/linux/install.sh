#!/bin/sh
# Hyper-VMware Guest Additions for Linux.
#
# The Linux kernel has the Hyper-V drivers (Linux Integration Services) since version 3.x.
# This script installs the user-space daemons from the distribution, enables them and
# shows the status:
#   KVP daemon     Data exchange (host name, IP addresses) with the host.
#   VSS daemon     File system freeze for live backups.
#   File copy      Copy-VMFile from the host to the guest (drag and drop).
#
# It also installs the Hyper-VMware agent, which mounts the shared folders at /mnt/hgfs
# and gives the "hvm-send" command, which copies files to the host.
#
# Usage: sh install.sh [--check] [--force]

GA_ROOT=$(cd "$(dirname "$0")/.." && pwd)
. "$GA_ROOT/common.sh"

# Give success when the system runs on Hyper-V.
linux_on_hyperv() {
    if [ -d /sys/bus/vmbus/devices ]; then
        return 0
    fi
    if ga_have systemd-detect-virt && [ "$(systemd-detect-virt 2>/dev/null)" = "microsoft" ]; then
        return 0
    fi
    grep -qi "Microsoft Corporation" /sys/class/dmi/id/sys_vendor 2>/dev/null \
        && grep -qi "Virtual Machine" /sys/class/dmi/id/product_name 2>/dev/null
}

# Read /etc/os-release into OS_ID, OS_LIKE and OS_NAME.
linux_read_release() {
    OS_ID=unknown
    OS_LIKE=
    OS_NAME=Linux
    if [ -r /etc/os-release ]; then
        # shellcheck disable=SC1091
        OS_ID=$(. /etc/os-release && echo "${ID:-unknown}")
        # shellcheck disable=SC1091
        OS_LIKE=$(. /etc/os-release && echo "${ID_LIKE:-}")
        # shellcheck disable=SC1091
        OS_NAME=$(. /etc/os-release && echo "${PRETTY_NAME:-Linux}")
    fi
}

# Give success when OS_ID or OS_LIKE contains one of the arguments.
linux_is() {
    for linux_want in "$@"; do
        for linux_have in $OS_ID $OS_LIKE; do
            if [ "$linux_have" = "$linux_want" ]; then
                return 0
            fi
        done
    done
    return 1
}

# Set PKG_FAMILY and PACKAGES for this distribution. PKG_FAMILY is empty when the
# distribution is not known.
linux_plan() {
    PKG_FAMILY=
    PACKAGES=
    AGENT_PACKAGES=
    if linux_is ubuntu; then
        PKG_FAMILY=apt
        PACKAGES="linux-cloud-tools-common linux-cloud-tools-$(uname -r)"
        AGENT_PACKAGES="cifs-utils python3"
    elif linux_is debian; then
        PKG_FAMILY=apt
        PACKAGES="hyperv-daemons"
        AGENT_PACKAGES="cifs-utils python3"
    elif linux_is rhel centos fedora rocky almalinux ol amzn; then
        PKG_FAMILY=rpm
        PACKAGES="hyperv-daemons"
        AGENT_PACKAGES="cifs-utils python3"
    elif linux_is suse opensuse opensuse-leap opensuse-tumbleweed sles; then
        PKG_FAMILY=zypper
        PACKAGES="hyper-v"
        AGENT_PACKAGES="cifs-utils python3"
    elif linux_is arch; then
        PKG_FAMILY=pacman
        PACKAGES="hyperv"
        AGENT_PACKAGES="cifs-utils python"
    elif linux_is alpine; then
        PKG_FAMILY=apk
        PACKAGES="hvtools"
        AGENT_PACKAGES="cifs-utils python3"
    fi
}

# Install PACKAGES with the package manager of PKG_FAMILY.
linux_install_packages() {
    if [ "$PKG_FAMILY" != apt ]; then
        PACKAGES="$PACKAGES $AGENT_PACKAGES"
        ga_info "Installing: $PACKAGES"
    fi
    case "$PKG_FAMILY" in
        apt)
            export DEBIAN_FRONTEND=noninteractive
            apt-get update -q || return 1
            if linux_is ubuntu && ! apt-cache show "linux-cloud-tools-$(uname -r)" >/dev/null 2>&1; then
                # A custom kernel has no versioned package. The meta package follows the "virtual" kernel.
                ga_warn "No package for kernel $(uname -r). Installing linux-cloud-tools-virtual."
                PACKAGES="linux-cloud-tools-common linux-cloud-tools-virtual"
            fi
            PACKAGES="$PACKAGES $AGENT_PACKAGES"
            ga_info "Installing: $PACKAGES"
            # shellcheck disable=SC2086
            apt-get install -y -q $PACKAGES
            ;;
        rpm)
            if ga_have dnf; then
                # shellcheck disable=SC2086
                dnf install -y $PACKAGES
            else
                # shellcheck disable=SC2086
                yum install -y $PACKAGES
            fi
            ;;
        zypper)
            # shellcheck disable=SC2086
            zypper --non-interactive install $PACKAGES
            ;;
        pacman)
            # Arch Linux does not support partial upgrades. Thus, the script updates the system too.
            # shellcheck disable=SC2086
            pacman -Syu --needed --noconfirm $PACKAGES
            ;;
        apk)
            # shellcheck disable=SC2086
            apk add $PACKAGES
            ;;
        *)
            return 1
            ;;
    esac
}

# The service names that the distributions use for the Hyper-V daemons.
LINUX_UNITS="hv-kvp-daemon hv-vss-daemon hv-fcopy-daemon hv-fcopy-uio-daemon \
hv_kvp_daemon hv_vss_daemon hv_fcopy_daemon hv_fcopy_uio_daemon \
hypervkvpd hypervvssd hypervfcopyd"

# Enable and start the Hyper-V daemons, then show their status.
# Argument 1: 1 to change the services, 0 to show the status only.
linux_services() {
    linux_found=0
    for unit in $LINUX_UNITS; do
        if ga_have systemctl; then
            systemctl cat "$unit.service" >/dev/null 2>&1 || continue
            linux_found=1
            if [ "$1" -eq 1 ]; then
                # Some units are "static" and start from udev. "enable" then fails, which is correct.
                systemctl enable "$unit.service" >/dev/null 2>&1
                systemctl start "$unit.service" >/dev/null 2>&1
            fi
            if systemctl is-active --quiet "$unit.service"; then
                ga_ok "Service $unit is running."
            else
                ga_warn "Service $unit is not running. The host can disable the matching integration service."
            fi
        elif ga_have rc-service; then
            [ -x "/etc/init.d/$unit" ] || continue
            linux_found=1
            if [ "$1" -eq 1 ]; then
                rc-update add "$unit" default >/dev/null 2>&1
                rc-service "$unit" start >/dev/null 2>&1
            fi
            if rc-service "$unit" status >/dev/null 2>&1; then
                ga_ok "Service $unit is running."
            else
                ga_warn "Service $unit is not running."
            fi
        fi
    done
    if [ "$linux_found" -eq 0 ]; then
        ga_warn "No Hyper-V daemon services are installed."
        return 1
    fi
    return 0
}

# Show which Hyper-V kernel drivers are active. Drivers that are built into the kernel
# can be missing from this list. This is not an error.
linux_drivers() {
    linux_active=
    for module in hv_vmbus hv_storvsc hv_netvsc hv_utils hv_balloon hyperv_keyboard hid_hyperv hyperv_fb hyperv_drm; do
        if [ -d "/sys/module/$module" ]; then
            linux_active="$linux_active $module"
        fi
    done
    if [ -n "$linux_active" ]; then
        ga_ok "Kernel drivers:$linux_active"
    else
        ga_info "No Hyper-V kernel drivers are listed in /sys/module. They can be built into the kernel."
    fi
}

# The folder of the agent files on this CD, and the install locations.
LINUX_AGENT_SRC="$GA_ROOT/linux/agent"
LINUX_AGENT_DIR=/usr/local/lib/hyper-vmware
LINUX_AGENT_UNIT=hyper-vmware-agent

# Install the Hyper-VMware agent: the program, the hvm-send command, the hv_sock module
# setting and the service. Then start the service.
linux_install_agent() {
    mkdir -p "$LINUX_AGENT_DIR" /mnt/hgfs || return 1
    install -m 0755 "$LINUX_AGENT_SRC/hyper-vmware-agent.py" "$LINUX_AGENT_DIR/hyper-vmware-agent" || return 1
    install -m 0755 "$LINUX_AGENT_SRC/hvm-send.sh" /usr/local/bin/hvm-send || return 1

    # Hyper-V sockets need the hv_sock module. Load it now and at each start.
    mkdir -p /etc/modules-load.d
    echo hv_sock > /etc/modules-load.d/hyper-vmware.conf
    modprobe hv_sock 2>/dev/null || ga_warn "The hv_sock module did not load. The kernel can have it built in."

    if ga_have systemctl; then
        install -m 0644 "$LINUX_AGENT_SRC/hyper-vmware-agent.service" "/etc/systemd/system/$LINUX_AGENT_UNIT.service" || return 1
        systemctl daemon-reload
        systemctl enable "$LINUX_AGENT_UNIT.service" >/dev/null 2>&1
        systemctl restart "$LINUX_AGENT_UNIT.service"
    elif ga_have rc-service; then
        install -m 0755 "$LINUX_AGENT_SRC/hyper-vmware-agent.openrc" "/etc/init.d/$LINUX_AGENT_UNIT" || return 1
        rc-update add "$LINUX_AGENT_UNIT" default >/dev/null 2>&1
        rc-service "$LINUX_AGENT_UNIT" restart >/dev/null 2>&1
    else
        ga_warn "No systemd or OpenRC. Start \"$LINUX_AGENT_DIR/hyper-vmware-agent daemon\" as root at boot."
    fi
    return 0
}

# Show the state of the Hyper-VMware agent.
linux_agent_status() {
    if [ ! -x "$LINUX_AGENT_DIR/hyper-vmware-agent" ]; then
        ga_warn "The Hyper-VMware agent (shared folders, hvm-send) is not installed."
        return 1
    fi
    if ga_have systemctl && systemctl is-active --quiet "$LINUX_AGENT_UNIT.service"; then
        ga_ok "The Hyper-VMware agent is running. Shared folders are in /mnt/hgfs."
    elif ga_have rc-service && rc-service "$LINUX_AGENT_UNIT" status >/dev/null 2>&1; then
        ga_ok "The Hyper-VMware agent is running. Shared folders are in /mnt/hgfs."
    else
        ga_warn "The Hyper-VMware agent is installed but not running."
    fi
    return 0
}

ga_parse_args "$@"
ga_require_root "$0" "$@"
ga_banner "Linux"

linux_on_hyperv
ga_require_hyperv $?

linux_read_release
ga_info "Distribution: $OS_NAME"
ga_info "Kernel: $(uname -r)"
linux_drivers

linux_plan
if [ -z "$PKG_FAMILY" ]; then
    ga_warn "This distribution ($OS_ID) is not known. Install the Hyper-V daemons (hv_kvp_daemon, hv_vss_daemon) from its packages."
    linux_services 0
    exit 3
fi

if [ "$GA_CHECK" -eq 0 ]; then
    linux_install_packages || ga_die "The package installation failed. Make sure that the guest has network access."
    ga_ok "Packages are installed."
fi

if [ "$GA_CHECK" -eq 0 ]; then
    linux_install_agent || ga_warn "The Hyper-VMware agent did not install. Shared folders and hvm-send are not available."
fi
linux_agent_status

if linux_services "$((1 - GA_CHECK))"; then
    echo
    echo "The Hyper-VMware Guest Additions are installed."
    exit 0
fi

if [ "$GA_CHECK" -eq 1 ]; then
    echo
    echo "The Hyper-V daemons are not installed. Run this script without --check to install them."
    exit 1
fi
ga_die "The Hyper-V daemons did not install correctly."
