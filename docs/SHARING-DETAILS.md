# Shared Folders, Drag and Drop and File Copy: Technical Details

This document is written in ASD-STE100 Simplified Technical English. For the overview and the procedures, see [SHARING.md](SHARING.md).

## 1. Parts

| Part | Folder | Function |
|---|---|---|
| `HyperVmware.Sharing` | `src/HyperVmware.Sharing` | Settings, Hyper-V socket address, agent protocol, received files, drop planner. It does not need Windows. |
| Host services | `src/HyperVmware/Services` | `WmiGuestFileCopyService` (Copy-VMFile), `LocalSharedFoldersService` (SMB), `ShareProvisioner` (elevated helper), `GuestAgentListener` and `GuestAgentBroker`. |
| User interface | `src/HyperVmware/ViewModels`, `Views` | `SharingViewModel`, `SharedFoldersDialog`, the `FileDrop` behavior and the console drop events. |
| Windows agent | `guest-additions/windows/agent` | `HyperVmwareAgent.ps1` with a C# part for the Hyper-V socket. A scheduled task starts it at each sign-in. |
| Linux agent | `guest-additions/linux/agent` | `hyper-vmware-agent.py`, a systemd or OpenRC service, and `hvm-send`. |
| Tests | `tests/HyperVmware.Sharing.Tests` | Unit tests, and tests that run both real agents against the host session over TCP. |
| Benchmark | `tools/SharingBenchmark` | Synthetic transfer and parsing benchmarks. CI does not run it. |

The services use a base class for the shared logic and a subclass for each environment (WMI, demo, remote host). `WmiVmContext` holds the WMI code that the Guest Additions and the file copy services share.

## 2. Channels

### 2.1 Host to guest: Copy-VMFile

`WmiGuestFileCopyService` calls `Msvm_GuestFileService.CopyFilesToGuest` with one `Msvm_CopyFileToGuestSettingData` for each file (`CreateFullPath` = true, `OverwriteExisting` = false). Before the first file, it sets `EnabledState` = 2 on `Msvm_GuestServiceInterfaceComponentSettingData` with `ModifyResourceSettings`, if the service is off.

- `DropPlanner` changes folders into single files. It does not follow links. It refuses a drop of more than 10 000 files.
- For a remote host, the service copies each file to `C:\ProgramData\Hyper-VMware\Transfer` through `\\HOST\C$` first, then deletes it.
- The guest folder comes from the agent (the desktop of the user). Without the agent, the `OSName` KVP item selects the Windows or Linux default.

### 2.2 Guest to host: the agent protocol

The agent connects to the host with a Hyper-V socket. It needs no network.

| Item | Value |
|---|---|
| Service GUID | `48564d57-facb-11e6-bd58-64006a7986d3`. The first part is the vsock port 0x48564D57 ("HVMW"), so Linux guests use AF_VSOCK, CID 2, port 1213615447. |
| Host registration | `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Virtualization\GuestCommunicationServices\{GUID}`, value `ElementName`. The elevated helper writes it. |
| Host listener | AF_HYPERV, VM ID `HV_GUID_WILDCARD`. The remote address gives the VM ID of the guest. Hyper-V sets it, so a guest cannot act as a different virtual machine. |
| Framing | One JSON line (UTF-8, `\n`) for each request and response, 64 KiB or less. After a "ready" response, raw file bytes follow. |

| Request | Fields | Response |
|---|---|---|
| `hello` (first) | `version`, `os`, `osName`, `user`, `dropFolder`, `agentVersion` | `version`, `vmName`, `guestToHost` |
| `shares` | none | `shares`: `domain`, `account`, `password`, `hosts`, `folders` (`name`, `shareName`, `readOnly`) |
| `put` | `path` (relative, `/` between folders), `size` | `ready`, then after the bytes, `savedPath` |
| `ping` | none | `ok` |

A failed request gives `{"ok":false,"error":"..."}`. A refused `put` has no "ready", so the guest does not send the bytes. An error during the bytes closes the connection.

### 2.3 Received files

`ReceivedFileWriter` makes each guest path safe:

- It refuses full paths, drive letters and `..`.
- It changes the characters `<>:"/\|?*` and control characters to `_`, and puts `_` before device names such as `CON`.
- It cuts names to 200 characters and paths to 32 levels.
- It adds " (2)", " (3)" and so on to the first part of a path that is in use. All files of one folder in one connection go to the same new folder.
- It writes to a `.part` file, and renames it only after all bytes came. On an error, it deletes the `.part` file.

The limit for one file is 64 GiB (`GuestAgentBroker.DefaultMaxReceiveBytes`).

## 3. Shared folders on the host

Each virtual machine has its own objects:

| Object | Name | Settings |
|---|---|---|
| Local account | `hvm_` and 16 hexadecimal digits of the VM GUID | Random 32-character password. Not in the Users group. Hidden from the sign-in screen. |
| SMB share | `HVM-<8 digits>-<name>$` | Hidden share. Only the account has access: Read, or Change. |
| Folder permission | — | The account gets ReadAndExecute, or Modify, with inheritance. |

`ShareProvisioner` first removes all shares of the virtual machine and all permissions of the account, then makes the objects for the new list. An empty list also deletes the account. It also registers the agent service.

The provisioner needs administrator rights. When Hyper-VMware does not run as administrator, it writes the request to a file in `%LOCALAPPDATA%\Hyper-VMware`, then starts itself with `--provision-sharing FILE` and the "runas" verb. The helper reads and deletes the file at once, and writes an error to `FILE.error.txt`.

The password is in `%LOCALAPPDATA%\Hyper-VMware\sharing-credentials.json`, encrypted with DPAPI for the current user. The file also holds the folder list that the host objects match, so the provisioner can remove old permissions. The settings are in `sharing-<host>.json` in the same folder.

## 4. Agents

| Item | Windows | Linux |
|---|---|---|
| Start | Scheduled task "Hyper-VMware Agent" at each sign-in (Users group), through `HyperVmwareAgent.vbs` without a window. | Service `hyper-vmware-agent` (systemd or OpenRC) as root. |
| Mount | `WScript.Network.MapNetworkDrive`, from Z: down. The drive label is the folder name. | `mount -t cifs` at `/mnt/hgfs/NAME`, with a credentials file in `/run/hyper-vmware` (mode 0600). The files belong to the first user with a UID of 1000 or more. |
| Update | Each 30 seconds. Drives for removed folders are removed. | Each 30 seconds. Mounts for removed folders are removed. |
| Send to host | Send To > Hyper-VMware Host (`-Send`). | `hvm-send FILE...`. |
| Status | `HyperVmwareAgent.ps1 -Status` | `hyper-vmware-agent status` |
| Log | `%LOCALAPPDATA%\Hyper-VMware\agent.log` | The service log. |
| Remove | `HyperVmwareAgent.ps1 -Uninstall` | Stop and disable the service, then delete `/usr/local/lib/hyper-vmware`. |

For tests, both agents connect over TCP when `HVM_AGENT_TCP=HOST:PORT` is set.

## 5. Security

- A guest gets only the shares of its own virtual machine. The VM ID comes from Hyper-V, and each virtual machine has its own account.
- The password goes to the guest only over the Hyper-V socket. On Linux, only root can read the credentials file.
- The guest can write only below `Downloads\Hyper-VMware\<VM name>`. The user can turn off copy from the guest in the settings of each virtual machine.
- The listener accepts 64 connections at the same time. A connection closes after 5 minutes without a request.

## 6. Benchmark

Run `dotnet run -c Release --project tools/SharingBenchmark`. Loopback TCP stands in for the Hyper-V socket. One result (Linux container, 4 cores, 512 MiB file):

| Case | Result |
|---|---|
| One large file, guest block 16 KiB to 1 MiB | 1 230 to 1 330 MiB/s |
| 2000 files of 4 KiB on one connection | about 3 700 files/s |
| Request line parsing | about 600 000 lines/s |
| Drop plan of 5000 files | 22 ms |
| Path rules | about 2.3 million paths/s |

The host buffer of 128 KiB gave the most stable result. 64 KiB and 1 MiB were 5 to 25 % slower in the same runs.
