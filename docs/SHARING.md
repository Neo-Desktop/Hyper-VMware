# Shared Folders, Drag and Drop and File Copy

This document is written in ASD-STE100 Simplified Technical English. For the protocol, the host objects and the security design, see [SHARING-DETAILS.md](SHARING-DETAILS.md).

## 1. Functions

Hyper-VMware gives the file functions of VMware Tools to Hyper-V guests:

| Function | VMware name | How Hyper-VMware does it | Guest agent necessary |
|---|---|---|---|
| Drop files on the console | Drag and drop | Copy-VMFile (Guest Service Interface) | No |
| VM > Copy Files to Guest | Drag and drop | Copy-VMFile (Guest Service Interface) | No |
| Copy files from the guest to the host | Drag and drop, copy and paste | Hyper-V socket to the application | Yes |
| Host folders in the guest | Shared folders | SMB share for each folder, mounted by the agent | Yes |

The guest agent is part of the Guest Additions CD. Install it with VM > Install Guest Additions, then run the installer in the guest.

## 2. Requirements

| Item | Requirement |
|---|---|
| Host | Windows 10, Windows Server 2016 or later. Shared folders and copy from the guest need Hyper-VMware on the host itself. |
| Windows guest | Windows 10, Windows Server 2016 or later for the agent. Drag and drop works on all guests with the integration services. |
| Linux guest | The hv_sock, hv_utils and CIFS kernel modules, Python 3.7 or later, cifs-utils. The Guest Additions install these. |
| Network | Shared folders use SMB. The guest must reach the host, for example through the Default Switch. The other functions do not need a network. |

## 3. Procedures

### 3.1 Share a host folder

1. Select the virtual machine.
2. Click VM > Shared Folders and Drag and Drop.
3. Click Add, then select the host folder.
4. If necessary, change the name or set Read-only.
5. Click OK. Windows asks for administrator rights one time for each change.

Result: Windows guests get each folder as a network drive, from Z: down. Linux guests get the folder at `/mnt/hgfs/NAME`. The agent updates the drives each 30 seconds.

### 3.2 Copy files into the guest

Do one of these steps:

- Drag files or folders from File Explorer onto the console or the tab of a running virtual machine.
- Click VM > Copy Files to Guest, then select the files.

The files go to the desktop of the guest user when the agent runs. Without the agent, they go to `C:\Users\Public\Desktop` (Windows) or `/tmp/hyper-vmware-drops` (Linux). The status bar shows the progress. An existing guest file is not replaced.

### 3.3 Copy files from the guest to the host

- Windows guest: right-click the files, then click Send to > Hyper-VMware Host.
- Linux guest: type `hvm-send FILE...`.

The files go to `Downloads\Hyper-VMware\<VM name>` on the host. Click VM > Open Files from Guest to open that folder.

### 3.4 Stop sharing

1. Click VM > Shared Folders and Drag and Drop.
2. Click Disabled, or remove the folders.
3. Click OK.

Result: Hyper-VMware removes the shares, the folder permissions and the account of the virtual machine. The agent removes the drives or mounts.

## 4. Problems

| Problem | Cause | Action |
|---|---|---|
| "The guest does not answer the file copy request" | The Guest Service Interface does not run in the guest. | Install the Guest Additions. On Linux, make sure that the hv_fcopy daemon runs. |
| The shared folders do not appear | The guest cannot reach the host over SMB. | Connect the guest to the Default Switch or an internal switch. Read `%LOCALAPPDATA%\Hyper-VMware\agent.log` (Windows) or `journalctl -u hyper-vmware-agent` (Linux). |
| The "Guest agent" line says "Not connected" | The agent does not run, or Hyper-VMware does not run on the host. | Run `HyperVmwareAgent.ps1 -Status` (Windows) or `hyper-vmware-agent status` (Linux) in the guest. |
| Shared folders are not available on a remote host | Hyper-V sockets do not leave the host. | Run Hyper-VMware on the host. |
