#!/bin/sh
# Hyper-VMware Guest Additions: setup for UNIX-like guests.
# This script finds the operating system family and starts the correct installer.
#
# Usage: sh install.sh [--check] [--force]
#   --check   Show the status only. The script does not change the guest.
#   --force   Continue when the script cannot find Hyper-V.

GA_ROOT=$(cd "$(dirname "$0")" && pwd)

case "$(uname -s)" in
    Linux)   exec sh "$GA_ROOT/linux/install.sh" "$@" ;;
    FreeBSD) exec sh "$GA_ROOT/freebsd/install.sh" "$@" ;;
    SunOS)   exec sh "$GA_ROOT/solaris/install.sh" "$@" ;;
    OpenBSD|NetBSD|DragonFly)
        echo "Hyper-VMware Guest Additions"
        echo
        echo "$(uname -s) has its Hyper-V drivers in the kernel. There is no installer for this system."
        echo "Use 'dmesg | grep -i hyperv' to see the drivers that the kernel found."
        exit 0
        ;;
    Darwin)
        echo "Hyper-VMware Guest Additions"
        echo
        echo "Hyper-V cannot run macOS guests. There is no installer for macOS."
        exit 3
        ;;
    *)
        echo "Hyper-VMware Guest Additions: the system '$(uname -s)' is not supported."
        exit 3
        ;;
esac
