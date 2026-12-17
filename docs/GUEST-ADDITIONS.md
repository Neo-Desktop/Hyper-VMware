# Hyper-VMware Guest Additions

This document is written in ASD-STE100 Simplified Technical English.

## 1. Purpose

VMware supplies VMware Tools on a CD image. Microsoft supplied the Hyper-V integration services on `vmguest.iso` until Windows Server 2012 R2. Newer hosts do not have that image, because the guest operating systems now contain the integration services.

The Hyper-VMware Guest Additions CD gives the same procedure as VMware Tools: insert the CD, then run one installer in the guest. The installer enables the integration services that the guest has, installs the missing parts from the package source of the guest, and shows the status.

## 2. Operating system families

The CD covers the families of VMware Tools that Hyper-V can run.

| Family | Entry point | What the installer does |
|---|---|---|
| Windows 7 / Server 2008 R2 and later | `setup.cmd` | Makes sure that the computer is a Hyper-V guest. Shows the integration services version and the host name. For Windows 6.1 to 6.3, tells you if update KB3063109 is missing. Enables each integration service that is disabled in the guest. On Windows 10 and later, installs the Hyper-VMware agent for shared folders and Send To > Hyper-VMware Host (see [SHARING.md](SHARING.md)). |
| Windows XP, Server 2003, Vista, Server 2008 | `setup.cmd` | Runs the Microsoft integration services setup from `windows\legacy` (x86 or amd64). On Windows without PowerShell, `setup.cmd` starts it directly. If the CD does not have these files, it tells you to use `vmguest.iso` from a Windows Server 2012 R2 host. See section 2.2. |
| Linux | `install.sh` | Installs the Hyper-V daemons (KVP, VSS, file copy) from the distribution packages. Enables and starts the daemon services (systemd or OpenRC). Shows the kernel drivers. Installs the Hyper-VMware agent (shared folders at `/mnt/hgfs`, `hvm-send`) with `cifs-utils` and Python 3. |
| FreeBSD 10.0 and later | `install.sh` | Makes sure that `devd` runs, because `devd` starts the KVP and VSS daemons. Starts a daemon that does not run. Shows the VMBus driver and the synthetic network adapters. |
| Solaris, illumos | `install.sh` | Shows the Hyper-V drivers that the kernel has. Microsoft does not supply integration services for these systems. |
| OpenBSD, NetBSD, DragonFly BSD | `install.sh` | Tells you that the drivers are in the kernel. |
| macOS | `install.sh` | Tells you that Hyper-V cannot run macOS. VMware supplies `darwin.iso`, but Hyper-V has no macOS support. |

### 2.1 Linux packages

| Distribution (`ID` or `ID_LIKE` in `/etc/os-release`) | Packages |
|---|---|
| `ubuntu` | `linux-cloud-tools-common` and `linux-cloud-tools-<kernel>`. If the kernel has no package, `linux-cloud-tools-virtual`. |
| `debian` | `hyperv-daemons` |
| `rhel`, `centos`, `fedora`, `rocky`, `almalinux`, `ol`, `amzn` | `hyperv-daemons` |
| `suse`, `opensuse*`, `sles` | `hyper-v` |
| `arch` | `hyperv`. The script uses `pacman -Syu`, because Arch Linux does not support partial upgrades. |
| `alpine` | `hvtools` |

For a different distribution, the script shows the status and stops with exit code 3.

### 2.2 Older Windows (legacy files)

Windows XP, Server 2003, Vista and Server 2008 do not contain Hyper-V drivers. The only drivers are from Microsoft, on `vmguest.iso` of Windows Server 2012 R2 and older hosts (`C:\Windows\System32\vmguest.iso`). These Microsoft files are not in the repository.

The CD gets the files from a `vmguest.iso` and puts all of its contents in `windows/legacy`:

| Where | Source of vmguest.iso |
|---|---|
| Release ISO | The URL in `.github/legacy-windows.env`. The repository secret `VMGUEST_ISO_URL`, when set, replaces it. The workflow `guest-additions.yml` downloads the same URL to make sure that it still gives a usable image. |
| Application | The first usable file of: `%LOCALAPPDATA%\Hyper-VMware\GuestAdditions\vmguest.iso`, then `vmguest.iso` in the System32 folder of the host (`\\HOST\ADMIN$\System32` for a remote host). |
| ISO tool | The option `--legacy PATH`. |

A file is usable when it is an ISO image with `support\x86\setup.exe` or `support\amd64\setup.exe`.

**CAUTION:** The legacy files are Microsoft software. The release ISO contains them. Make sure that the Microsoft license terms let you distribute them in a public release.

## 3. Use the CD

1. In Hyper-VMware, select the virtual machine.
2. Click VM > Install Guest Additions.
3. If the DVD drive contains a different disc, click Yes to replace it.
4. In the guest, run the installer:
   - Windows: open the CD and run `setup.cmd`. Windows asks for administrator rights.
   - Linux, FreeBSD, Solaris: mount the CD, then type `sudo sh /mnt/install.sh` (use the mount point of your system).

Each installer accepts a check mode: `setup.cmd /check` or `sh install.sh --check`. In check mode, the installer does not change the guest.

### 3.1 Exit codes

| Code | Meaning |
|---|---|
| 0 | The guest is ready. |
| 1 | An operation failed, or a service is not enabled. |
| 2 | The guest is not on Hyper-V. Use `--force` (UNIX) or `-Force` (Windows) to continue. |
| 3 | The system or its version is not supported. |
| 64 | The command line is not correct (UNIX only). |

## 4. How the application inserts the CD

1. `GuestAdditionsImage` (project `HyperVmware.GuestAdditions`) reads the installers from its embedded resources. They come from the `guest-additions` folder at the root of the repository.
2. It writes an ISO 9660 image with Joliet names. The volume label is `HYPERVMWARE_ADDS`. The file name contains a version: the first 12 hexadecimal digits of a SHA-256 hash of all paths and contents. A changed installer thus gives a new file, and the application writes each version only one time.
3. The service puts the image on the host:
   - Local host: `%ProgramData%\Hyper-VMware\GuestAdditions`.
   - Remote host: the application writes the image to `%LOCALAPPDATA%\Hyper-VMware\GuestAdditions`, then copies it to `\\HOST\C$\ProgramData\Hyper-VMware\GuestAdditions`. The copy uses the Windows account of the user, not the credentials of the WMI connection.
4. `WmiGuestAdditionsService` finds the DVD drive of the virtual machine. It prefers a drive that has a Guest Additions CD, then an empty drive, then the first drive.
5. If the virtual machine has no DVD drive, the service adds one in the first free slot. Generation 1 uses the IDE controllers. Generation 2 uses the SCSI controllers. Hyper-V adds an IDE drive only when the virtual machine is off.
6. The service changes the disc with `ModifyResourceSettings`, or inserts a disc with `AddResourceSettings`, and waits for the job.

In demo mode (`--demo`), `DemoGuestAdditionsService` writes the real image to the local folder, but it does not change a virtual machine.

## 5. Change the installers

1. Edit the files in `guest-additions`. Keep LF line endings for `.sh` files and CRLF for Windows files. `.gitattributes` sets them.
2. Run `dotnet test tests/HyperVmware.GuestAdditions.Tests`. The tests make sure that the image contains each file, that the line endings are correct and that the ISO can be read.
3. The CI workflow `guest-additions.yml` also runs ShellCheck and PSScriptAnalyzer.

## 6. Release

Each release and each nightly build contains `HyperVmware-GuestAdditions-<label>.iso` and a `.sha256` checksum file. The workflow `package.yml` writes them. It gets `vmguest.iso` first (see section 2.2). To get the ISO without a release, run the workflow by hand (Actions > package > Run workflow). The files are then a workflow artifact. For the release process, see [RELEASES.md](RELEASES.md).

To write the ISO on your computer, type:

```
dotnet run --project tools/GuestAdditionsIso -- --output artifacts
```

The option `--name FILE` sets the file name. Without it, the name contains the content version. The option `--legacy PATH` adds the legacy Windows files from a `vmguest.iso` (see section 2.2).

## 7. Limits

- The Linux installer needs network access to the package source of the distribution.
- For a remote host, the account of the user must have write access to the administrative share `C$` of the host. If the copy fails, the error message gives the two paths. Copy the image manually, then try again.
- The remote path assumes that the host has its ProgramData folder on drive C.
- The application does not enable integration services on the host side. Enable the Guest Service Interface in the virtual machine settings if you need file copy from the host.
