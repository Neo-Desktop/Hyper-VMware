# Hyper-VMware

Hyper-VMware is a replacement front end for Microsoft Hyper-V. It has a look and feel like VMware Workstation.

This first version connects to a local or remote Hyper-V host and shows its virtual machines. It shows a library tree, a Home tab with a list of all virtual machines, and a summary tab for each virtual machine. The list refreshes each 5 seconds. The settings dialog (VM > Settings, Ctrl+D) changes memory, processors, disks, network adapters, firmware, TPM, integration services and more. Power control and snapshots are not available yet.

Run it with `dotnet run --project src/HyperVmware`. Add `-- --demo` to see sample data on a computer without Hyper-V.

For full instructions, see [docs/USER-GUIDE.md](docs/USER-GUIDE.md). For the design, see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).
