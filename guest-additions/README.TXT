HYPER-VMWARE GUEST ADDITIONS
============================

This CD makes a guest operating system ready for Hyper-V. It installs or
enables the Hyper-V integration services: heartbeat, guest shutdown, time
synchronization, data exchange, backup (VSS) and file copy.

All scripts accept a check mode. In check mode, a script shows the status
and does not change the guest.


WINDOWS
-------
Open the CD and run setup.cmd. Windows asks for administrator rights.

    setup.cmd           Install or enable the integration services.
    setup.cmd /check    Show the status only.

Supported: Windows 7 and Windows Server 2008 R2 and later.
Windows 7, 8, 8.1 and Windows Server 2008 R2, 2012, 2012 R2 need update
KB3063109. The script tells you when it is missing.
Windows XP, Server 2003, Vista and Server 2008: if this CD has the folder
windows\legacy, setup.cmd runs the Microsoft integration services setup
from it. If not, use vmguest.iso from a Windows Server 2012 R2 host.

Unity mode (guest windows on the host desktop) needs one more step.
Run this as administrator, then sign out of the guest desktop:

    powershell -ExecutionPolicy Bypass -File windows\enable-unity.ps1

It needs Windows Pro, Enterprise, Education or Server. Use -Undo to remove it.


LINUX
-----
Mount the CD and run install.sh as root:

    sudo mount /dev/cdrom /mnt
    sudo sh /mnt/install.sh
    sudo sh /mnt/install.sh --check

The script installs the Hyper-V daemons from the package repositories of the
distribution. The guest must have network access.

    Ubuntu and derivatives          linux-cloud-tools
    Debian and derivatives          hyperv-daemons
    RHEL, Fedora, Rocky, Alma, OL   hyperv-daemons
    openSUSE and SLES               hyper-v
    Arch Linux                      hyperv
    Alpine Linux                    hvtools


FREEBSD
-------
    mount -t cd9660 /dev/cd0 /mnt
    sh /mnt/install.sh

FreeBSD 10.0 and later have the drivers and daemons in the base system. The
script makes sure that devd and the KVP and VSS daemons run.


SOLARIS AND ILLUMOS
-------------------
    sh /mnt/install.sh

The script shows the Hyper-V drivers that the system has. Microsoft does not
supply integration services for these systems.


OTHER SYSTEMS
-------------
OpenBSD, NetBSD and DragonFly BSD have their Hyper-V drivers in the kernel.
Hyper-V cannot run macOS guests.


EXIT CODES
----------
    0   The guest is ready.
    1   An operation failed, or a service is not enabled.
    2   The guest is not on Hyper-V. Use --force (Linux, BSD) or -Force (Windows).
    3   The system or its version is not supported.


SHARED FOLDERS AND FILE COPY
----------------------------
On Windows 10, Windows Server 2016 and later, and on Linux, the installer
also installs the Hyper-VMware agent. The agent connects to Hyper-VMware on
the host and:

  - mounts the shared folders of the virtual machine. Windows: network
    drives from Z: down. Linux: /mnt/hgfs/NAME.
  - copies files to the host. Windows: right-click, Send to > Hyper-VMware
    Host. Linux: hvm-send FILE...

Set the shared folders on the host with VM > Shared Folders and Drag and
Drop. Files that you drop on the console go to the desktop of the guest.
