# Hyper-VMware

Hyper-VMware is a replacement front end for Microsoft Hyper-V. It has a look and feel like VMware Workstation.

This first version connects to a local or remote Hyper-V host and shows its virtual machines. It shows a library tree, a Home tab with a list of all virtual machines, and a summary tab for each virtual machine. When a virtual machine is on, its tab shows the live console, with full screen and remote access through Remote Desktop. When it is suspended, the tab shows a screenshot of its desktop. The list refreshes each 5 seconds. The settings dialog (VM > Settings, Ctrl+D) changes memory, processors, disks, network adapters, firmware, integration services and more. Its Access Control page encrypts and shields a virtual machine with a virtual TPM and a key protector. Power control and snapshots are not available yet.

Run it with `dotnet run --project src/HyperVmware`. Add `-- --demo` to see sample data on a computer without Hyper-V.

For full instructions, see [docs/USER-GUIDE.md](docs/USER-GUIDE.md). For the design, see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).
