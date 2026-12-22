# hvrun: Command Line Control

`hvrun.exe` controls Hyper-V virtual machines from scripts. It uses the commands and the keywords of VMware `vmrun`, so you can use your vmrun scripts with small changes. For all commands, flags, output formats and differences from vmrun, see [HVRUN-DETAILS.md](HVRUN-DETAILS.md).

## 1. Get hvrun

`hvrun.exe` is in the release zip file, next to `HyperVmware.exe`. It does not need the .NET runtime.

To build it from the source, use the .NET 8 SDK on Windows:

```
dotnet run --project src/HyperVmware.Cli -- list
```

## 2. Requirements

- Run `hvrun` as administrator, or as a member of the Hyper-V Administrators group. `hvrun` does not ask for administrator rights itself, because scripts cannot answer the prompt.
- For a remote host, use the same requirements as for a remote host in the application. See [REMOTE-HOSTS.md](REMOTE-HOSTS.md).

## 3. Examples

```
hvrun list
hvrun start "Ubuntu Server"
hvrun stop "Ubuntu Server" hard
hvrun snapshot "Ubuntu Server" "Before upgrade"
hvrun listSnapshots "Ubuntu Server" showTree
hvrun revertToSnapshot "Ubuntu Server" "Before upgrade"
hvrun -h hv01 -u LAB\admin listAll
hvrun clone "Ubuntu Server" "D:\VMs\Test server" linked
hvrun getGuestIPAddress "Ubuntu Server" -wait
hvrun -gu admin -gp secret runProgramInGuest "Windows 11" C:\Windows\System32\ipconfig.exe /all
```

A virtual machine is its name or its GUID. A snapshot is its name, a path such as `Base/Updates`, or its GUID.

## 4. Commands

| Command | Function |
|---|---|
| `start VM [gui\|nogui]` | Power on, or resume a suspended or paused virtual machine. |
| `stop VM [soft\|hard]` | Shut down the guest (soft, the default), or power off (hard). |
| `reset VM [soft\|hard]` | Shut down and start again (soft, the default), or reset (hard). |
| `suspend VM` | Save the state and stop. |
| `pause VM`, `unpause VM` | Pause or resume. |
| `getState VM` | Write the power state as one word. |
| `list`, `listAll` | Write the running virtual machines, or all virtual machines. |
| `listSnapshots VM [showTree]` | Write the snapshots. |
| `snapshot VM NAME` | Take a snapshot. |
| `deleteSnapshot VM SNAPSHOT [andDeleteChildren]` | Delete a snapshot. |
| `revertToSnapshot VM SNAPSHOT` | Go to a snapshot. |
| `clone VM FOLDER full\|linked` | Make a full or linked clone in a new folder. |
| `deleteVM VM` | Delete a virtual machine and its disks. You cannot undo this, and there is no question first. |
| `captureScreen VM FILE` | Write a picture of the display to a PNG file. |
| `getGuestIPAddress VM [-wait]` | Write the IP address of the guest. |
| `runProgramInGuest VM PROGRAM [ARGUMENTS]` | Run a program in a Windows guest and write its output. |
| `copyFileFromHostToGuest VM HOSTFILE GUESTFILE` | Copy a file to the guest. |
| `copyFileFromGuestToHost VM GUESTFILE HOSTFILE` | Copy a file from a Windows guest. |

`runProgramInGuest` and `copyFileFromGuestToHost` need a guest account: put `-gu USER -gp PASSWORD` before the command. They work only on the Hyper-V host itself.

The exit code is 0 when the command is done, 1 when it fails and 2 when the command line is not correct.
