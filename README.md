# Hyper-VMware

Hyper-VMware is a replacement front end for Microsoft Hyper-V. It has the look and feel of VMware Workstation, and it adds VMware Workstation features to Hyper-V.

![The Home tab with all virtual machines](docs/images/home.png)

## Summary

- Manage this computer and remote Hyper-V hosts in one window, with a library tree, folders, tags and search.
- Use the live console with full screen, multiple monitors, Unity mode, Remote Desktop and VNC.
- Create virtual machines with Easy Install, import VMware (.vmx, .vmdk) and OVF/OVA virtual machines, and export virtual machines to OVF/OVA.
- Change all virtual machine settings, including GPU partitions, PCI devices and encryption.
- Use snapshots with AutoProtect, clones, live migration, teams, resource metering, virtual disk utilities and the virtual network editor.
- Install the Guest Additions for shared folders, drag and drop and file copy, and connect USB devices.
- Set up Hyper-V Replica and the host settings. The application follows the light or dark theme of Windows.
- Control virtual machines from scripts with `hvrun.exe`, which has the commands of VMware vmrun.

For the full list of features, see [docs/FEATURES.md](docs/FEATURES.md).

![The tab of a running virtual machine](docs/images/vm-tab.png)

## Start

Download the latest release or nightly build from the [Releases](../../releases) page (see [docs/RELEASES.md](docs/RELEASES.md)).

To build and run from the source, use the .NET 8 SDK on Windows:

```
dotnet run --project src/HyperVmware
```

Add `-- --demo` to see sample data on a computer without Hyper-V.

## Documentation

- [Features](docs/FEATURES.md): all features, with a link to each guide.
- [User guide](docs/USER-GUIDE.md): full instructions.
- [Architecture](docs/ARCHITECTURE.md): the design of the application.
- [Guest drivers](docs/DRIVERS.md): our own Hyper-V drivers for MS-DOS, Windows 3.x to 2000 and NT 3.51.

## License

Hyper-VMware has the [GNU AGPL version 3 only](LICENSE) license. A commercial license is also available. For the terms, the commercial license and the contribution terms, see [LICENSING.md](LICENSING.md).
