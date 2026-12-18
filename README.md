# Hyper-VMware

Hyper-VMware is a replacement front end for Microsoft Hyper-V. It has a look and feel like VMware Workstation.

This first version connects to this computer and to any number of remote Hyper-V hosts at the same time, and shows their virtual machines in one window. It keeps the host list between sessions. It shows a library tree with folders, tags and search, a Home tab with a list of all virtual machines, and a summary tab for each virtual machine. When a virtual machine is on, its tab shows the live console, with full screen, multiple monitors, Unity mode (guest windows on the host desktop) and remote access through Remote Desktop or VNC. When it is suspended, the tab shows a screenshot of its desktop. The list refreshes each 5 seconds. You can export a virtual machine to a folder and import it again, on the same host or on a different host. VM > Install Guest Additions puts a Guest Additions CD into a virtual machine, like VMware Tools. Shared folders, drag and drop to the guest, and file copy from the guest work like the VMware Tools file functions. The settings dialog (VM > Settings, Ctrl+D) changes memory, processors, disks, network adapters, firmware, integration services and more. Its Access Control page encrypts and shields a virtual machine with a virtual TPM and a key protector. The Snapshot Manager (Ctrl+M) shows the snapshot tree, and takes, reverts, branches and deletes snapshots. You can also make full clones and linked clones of a virtual machine. The toolbar and the VM > Power menu power on, shut down, suspend, power off and reset a virtual machine.

To connect USB devices of this computer to a virtual machine, see [docs/USB-PASSTHROUGH.md](docs/USB-PASSTHROUGH.md).

Download the latest release or nightly build from the Releases page of the repository (see [docs/RELEASES.md](docs/RELEASES.md)), or run it with `dotnet run --project src/HyperVmware`. Add `-- --demo` to see sample data on a computer without Hyper-V.

Click Edit > Virtual Network Editor to make, change and remove virtual switches: bridged (external), NAT, host-only (internal) and private. See [docs/NETWORK-EDITOR.md](docs/NETWORK-EDITOR.md).

The New Virtual Machine wizard creates virtual machines, with Easy Install (unattended setup) for Windows, Ubuntu and the Red Hat family. See [docs/NEW-VM-WIZARD.md](docs/NEW-VM-WIZARD.md).

Edit > Preferences (Ctrl+P) sets the default folder for virtual machines, the hotkeys and the update check. By default, the close button keeps the application running in the notification area. The Help menu opens the documentation, checks for updates and helps you report a problem. See [docs/PREFERENCES.md](docs/PREFERENCES.md).

For full instructions, see [docs/USER-GUIDE.md](docs/USER-GUIDE.md). For the Guest Additions, see [docs/GUEST-ADDITIONS.md](docs/GUEST-ADDITIONS.md). For shared folders and drag and drop, see [docs/SHARING.md](docs/SHARING.md). For the design, see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).
