# Hyper-VMware Features

This document gives a short description of each feature and a link to its guide. For full instructions, see the [user guide](USER-GUIDE.md).

## Hosts and library

- Connect to this computer and to any number of remote Hyper-V hosts at the same time. The application keeps the host list between sessions. The Browse buttons show the files of the remote host. See [REMOTE-HOSTS.md](REMOTE-HOSTS.md).
- Sort virtual machines in a library tree with folders and tags, and find them with search. See [LIBRARY.md](LIBRARY.md).
- The Home tab shows a list of all virtual machines, with CPU and memory graphs. The list refreshes each 5 seconds.
- A library folder can be a team. Its virtual machines power on in a start order with a delay, and power off together. See [TEAMS.md](TEAMS.md).
- Select more than one virtual machine with Ctrl+click and Shift+click. The power and snapshot commands act on all selected virtual machines. See [MULTI-SELECT.md](MULTI-SELECT.md).
- The thumbnail bar shows a live picture of each powered-on virtual machine. Click a picture to switch to its tab. See [THUMBNAIL-BAR.md](THUMBNAIL-BAR.md).

## Console and display

![The live console of a running virtual machine](images/vm-tab-console.png)

- When a virtual machine is on, its tab shows the live console. When it is suspended, the tab shows a screenshot of its desktop.
- Use full screen, multiple monitors and Unity mode (guest windows on the host desktop). See [UNITY-AND-MONITORS.md](UNITY-AND-MONITORS.md).
- Stretch a low-resolution guest to fill the console or the full screen, with or without its aspect ratio (View > Stretch Guest). See [CONSOLE.md](CONSOLE.md#stretch-the-guest-display).
- Get remote access through Remote Desktop or VNC. See [VNC.md](VNC.md).
- The console can use a basic or an enhanced session, with drives, printers, sound and smart cards of this computer in the guest. It has Send Key, Type Clipboard Text and Removable Devices commands. See [CONSOLE.md](CONSOLE.md).
- VM > Capture Screen saves a picture of the guest screen to a PNG file.

## Create and import virtual machines

- The New Virtual Machine wizard creates virtual machines. Easy Install (unattended setup) installs Windows, Ubuntu and the Red Hat family. The wizard can use an existing disk and add a virtual TPM. See [NEW-VM-WIZARD.md](NEW-VM-WIZARD.md).
- File > Import VMware or OVF Virtual Machine imports VMware virtual machines (.vmx), OVF and OVA packages, and VMware disks (.vmdk). It converts the disks to VHDX and maps the hardware. See [VMWARE-IMPORT.md](VMWARE-IMPORT.md).
- Export a virtual machine to a folder, and import it again on the same host or on a different host. The import keeps the snapshots, and lets you select a different virtual switch when the host does not have the original one. Export one snapshot as a new virtual machine from the Snapshot Manager. See [EXPORT-IMPORT.md](EXPORT-IMPORT.md).
- File > Export to OVF exports a virtual machine to an OVF or OVA package for VMware and VirtualBox. It converts the disks to VMDK and maps the hardware. See [OVF-EXPORT.md](OVF-EXPORT.md).

## Settings

![The Memory page of the settings dialog](images/settings-memory.png)

- VM > Settings (Ctrl+D) changes memory, processors, disks, network adapters, firmware, integration services and more. It also moves a drive to a different controller. See [VM-SETTINGS.md](VM-SETTINGS.md).
- Disk IOPS limits, trunk and private VLANs, bandwidth weight, virtual NUMA, video resolution and battery pass-through. See [VM-SETTINGS-ADVANCED.md](VM-SETTINGS-ADVANCED.md).
- Legacy network adapters, key storage drives, physical (pass-through) disks, shared disks and VHD Set files. See [VM-SETTINGS-DEVICES.md](VM-SETTINGS-DEVICES.md).
- Add GPU partitions (GPU-P) and host PCI devices (Discrete Device Assignment). See [GPU-AND-PCI-PASSTHROUGH.md](GPU-AND-PCI-PASSTHROUGH.md).
- Generation 1 virtual machines have a floppy drive. Create, insert and eject floppy images in the settings or in VM > Removable Devices. Raw (.img, .ima, .flp, .dsk), ImageDisk (.imd), WinImage (.imz) and gzip images, and 160 KB to 1.2 MB disks, become a .vfd copy automatically. See [FLOPPY-IMAGES.md](FLOPPY-IMAGES.md).
- The Access Control page encrypts and shields a virtual machine with a virtual TPM and a key protector. See [VM-ENCRYPTION.md](VM-ENCRYPTION.md).

## Manage virtual machines

- The toolbar and the VM > Power menu power on, shut down, suspend, pause, power off and reset a virtual machine.
- Right-click a virtual machine for all its commands, including Rename (F2), Delete from Disk (Del) and Upgrade Configuration Version. See [MANAGE-VMS.md](MANAGE-VMS.md).
- The Snapshot Manager (Ctrl+M) shows the snapshot tree. It takes, reverts, branches and deletes snapshots, and shows the settings of a snapshot. See [SNAPSHOTS.md](SNAPSHOTS.md).
- AutoProtect takes a snapshot each half hour, hour or day while a virtual machine runs, and keeps a maximum number of AutoProtect snapshots. See [SNAPSHOTS.md](SNAPSHOTS.md#210-use-autoprotect).
- A virtual machine can revert to its snapshot or take a new snapshot each time it powers off. See [SNAPSHOTS.md](SNAPSHOTS.md#211-revert-or-take-a-snapshot-at-power-off).
- Make full clones and linked clones of a virtual machine, also from a snapshot in the Snapshot Manager. See [CLONE.md](CLONE.md).
- Template mode protects the parent of linked clones: its snapshots and disks cannot be deleted or moved. See [TEMPLATES.md](TEMPLATES.md).
- VM > Manage > Migrate moves a virtual machine to a different host while it runs (live migration), to a different folder, or both. See [MIGRATION.md](MIGRATION.md).
- The summary page of a running virtual machine shows live CPU, memory, disk and network graphs, and the IP addresses and operating system of the guest. See [PERFORMANCE.md](PERFORMANCE.md).
- VM > Manage > Resource Metering shows the average processor, memory, disk and network use over time, and turns metering on, off or resets it. See [RESOURCE-METERING.md](RESOURCE-METERING.md).

## Disks and networks

- VM > Manage > Virtual Disk Utilities maps a virtual disk on the host and compacts it. It converts a disk between VHD and VHDX, and between dynamic and fixed size. It also changes the size of a disk, merges a differencing disk and connects a parent disk again. Edit > Virtual Disk Utilities opens any disk file on the host and makes new disks. See [DISK-UTILITIES.md](DISK-UTILITIES.md).
- Edit > Hyper-V Settings changes the default folders, NUMA spanning, live migration, storage migration and enhanced session mode of a host. See [HOST-SETTINGS.md](HOST-SETTINGS.md).
- Hyper-V Replica keeps a copy of a virtual machine on a second server. VM > Manage > Replication enables it and does test failover, planned failover and reverse replication. Edit > Replica Server Settings makes a host a Replica server. See [REPLICATION.md](REPLICATION.md).
- Edit > Virtual SAN Manager makes virtual SANs from the Fibre Channel ports of the host. The settings dialog adds virtual Fibre Channel adapters. See [VIRTUAL-SAN.md](VIRTUAL-SAN.md).
- Edit > Virtual Network Editor makes, changes and removes virtual switches: bridged (external), NAT, host-only (internal) and private. It also has DHCP for NAT and host-only networks, Switch Embedded Teaming, switch extensions and the MAC address range. See [NETWORK-EDITOR.md](NETWORK-EDITOR.md).

## Guest integration

- VM > Install Guest Additions puts a Guest Additions CD into a virtual machine, like VMware Tools. See [GUEST-ADDITIONS.md](GUEST-ADDITIONS.md).
- Shared folders, drag and drop to the guest, and file copy from the guest work like the VMware Tools file functions. See [SHARING.md](SHARING.md).
- Connect USB devices of this computer to a virtual machine. See [USB-PASSTHROUGH.md](USB-PASSTHROUGH.md).

## Application

- Edit > Preferences (Ctrl+P) sets the default folder for virtual machines, the hotkeys and the update check. See [PREFERENCES.md](PREFERENCES.md).
- By default, the close button keeps the application running in the notification area.
- The Help menu opens the documentation, checks for updates and helps you report a problem.
- The application uses the light or dark theme of Windows, and changes immediately when the Windows setting changes. See [THEMES.md](THEMES.md).
- Releases and nightly builds are on the Releases page. See [RELEASES.md](RELEASES.md).
- `hvrun.exe` controls virtual machines from scripts with the commands of VMware vmrun: start, stop, reset, suspend, pause, list, snapshots, clone, delete, screen capture, guest IP address, guest programs and file copies. See [HVRUN.md](HVRUN.md).
