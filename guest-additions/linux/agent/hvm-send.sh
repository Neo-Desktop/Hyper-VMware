#!/bin/sh
# Copy files and folders from this guest to the Hyper-VMware host.
# Usage: hvm-send FILE_OR_FOLDER...
exec /usr/bin/python3 /usr/local/lib/hyper-vmware/hyper-vmware-agent send "$@"
