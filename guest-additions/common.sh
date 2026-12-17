# Hyper-VMware Guest Additions: functions that all UNIX-like installers use.
# Do not run this file. The installers read it with the "." command.
#
# Exit codes of the installers:
#   0   The guest is ready.
#   1   An operation failed.
#   2   The guest is not on Hyper-V. Use --force to continue.
#   3   The script does not support this system or this version.
#   64  The command line is not correct.

GA_CHECK=0
GA_FORCE=0

# Print the usage text.
ga_usage() {
    echo "Usage: sh install.sh [--check] [--force]"
    echo "  --check   Show the status only. Do not change the guest."
    echo "  --force   Continue when Hyper-V is not found."
}

# Read the command line options into GA_CHECK and GA_FORCE.
# Arguments: the command line of the installer.
ga_parse_args() {
    for ga_arg in "$@"; do
        case "$ga_arg" in
            --check) GA_CHECK=1 ;;
            --force) GA_FORCE=1 ;;
            -h|--help) ga_usage; exit 0 ;;
            *) echo "Unknown option: $ga_arg" >&2; ga_usage >&2; exit 64 ;;
        esac
    done
}

# Print the title of the installer.
# Argument 1: the name of the operating system family.
ga_banner() {
    echo "Hyper-VMware Guest Additions for $1"
    if [ "$GA_CHECK" -eq 1 ]; then
        echo "Check mode: the script does not change this system."
    fi
    echo
}

# Print a line of information.
ga_info() { echo "  [INFO] $*"; }

# Print a line for a good result.
ga_ok() { echo "  [ OK ] $*"; }

# Print a line for a possible problem.
ga_warn() { echo "  [WARN] $*"; }

# Print a line for an error.
ga_fail() { echo "  [FAIL] $*" >&2; }

# Print an error and stop with exit code 1.
ga_die() { ga_fail "$*"; exit 1; }

# Give success when a command is on the PATH.
# Argument 1: the command name.
ga_have() { command -v "$1" >/dev/null 2>&1; }

# Make sure that the installer runs as root. Without root, the function starts the
# installer again with sudo or doas. In check mode, root is not necessary.
# Argument 1: the path of the installer. Other arguments: its command line.
ga_require_root() {
    ga_script="$1"
    shift
    if [ "$GA_CHECK" -eq 1 ] || [ "$(id -u)" -eq 0 ]; then
        return 0
    fi
    if ga_have sudo; then
        exec sudo sh "$ga_script" "$@"
    elif ga_have doas; then
        exec doas sh "$ga_script" "$@"
    fi
    ga_die "Run this script as root, or install sudo."
}

# Stop with exit code 2 when the guest is not on Hyper-V, unless --force is set.
# Argument 1: 0 when Hyper-V was found, other values when it was not found.
ga_require_hyperv() {
    if [ "$1" -eq 0 ]; then
        ga_ok "This system runs on Hyper-V."
        return 0
    fi
    if [ "$GA_FORCE" -eq 1 ]; then
        ga_warn "Hyper-V was not found. The script continues because of --force."
        return 0
    fi
    ga_fail "Hyper-V was not found. This CD is for Hyper-V guests only. Use --force to continue."
    exit 2
}
