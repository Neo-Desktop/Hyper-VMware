# hvrun: Details

This document gives the details of `hvrun.exe`. For the overview, see [HVRUN.md](HVRUN.md).

## 1. Syntax

```
hvrun [-T hyperv] [-h HOST] [-u USER] [-p PASSWORD] [-gu USER] [-gp PASSWORD] [--timeout SECONDS] COMMAND [PARAMETERS]
```

The flags must come before the command.

| Flag | Function |
|---|---|
| `-h HOST` | The Hyper-V host. The default is this computer. As in vmrun, `-h` is the host and not help. |
| `-u USER` | The user name for a remote host, for example `LAB\admin`. The default is the current user. |
| `-p PASSWORD` | The password for `-u`. When you give `-u` without `-p`, hvrun reads the password from the environment variable `HVRUN_PASSWORD`. Use the variable when you do not want the password in the command history. |
| `-gu USER` | The user name of an account in the guest, for example `admin` or `LAB\admin`. Only the commands that sign in to the guest use it (see section 6). |
| `-gp PASSWORD` | The password for `-gu`. Without `-gp`, hvrun reads the password from the environment variable `HVRUN_GUEST_PASSWORD`. |
| `-T hyperv` | Accepted for vmrun scripts. Other host types (for example `ws`) are an error. |
| `--timeout SECONDS` | The maximum time that a power command waits for the final state, or `getGuestIPAddress -wait` for an address. The default is 300. `0` does not wait after the host accepts the operation. |
| `help [COMMAND]`, `--help`, `-?` | Write the help, or the help of one command. |

The command names and the keywords are not case-sensitive.

## 2. Virtual machines and snapshots

vmrun finds a virtual machine by the path of its `.vmx` file. Hyper-V has no such file, so hvrun uses:

- The display name. The comparison is not case-sensitive. When two virtual machines have the same name, hvrun stops with an error that gives their GUIDs.
- The GUID, with or without braces. A GUID match comes before a name match.

hvrun finds a snapshot (a Hyper-V checkpoint) by:

- The name. When two snapshots have the same name, hvrun stops with an error that gives their paths and GUIDs.
- The path: the names from the first snapshot, with `/` between them, for example `Base/Updates`. This is the same as in vmrun.
- The GUID.

hvrun does not show recovery checkpoints that backup software makes, as the Snapshot Manager does. A path skips them.

## 3. Power commands

| Command | Keyword | Hyper-V operation | Final state |
|---|---|---|---|
| `start` | `gui` (default), `nogui` | Start, or resume from saved or paused | `poweredOn` |
| `stop` | `soft` (default) | Shut down the guest through the shutdown integration service | `poweredOff` |
| `stop` | `hard` | Turn off | `poweredOff` |
| `reset` | `soft` (default) | Shut down the guest, wait until it is off, then start | `poweredOn` |
| `reset` | `hard` | Reset | `poweredOn` |
| `suspend` | `soft` (default), `hard` | Save | `suspended` |
| `pause` | none | Pause | `paused` |
| `unpause` | none | Resume. The virtual machine must be paused. | `poweredOn` |

Rules:

1. Before the first operation, hvrun checks the state with the same rules as the toolbar of the application. When the state does not allow the operation (for example, `stop` on a virtual machine that is off), hvrun stops with exit code 1 and sends no request.
2. After the last operation, hvrun waits until the virtual machine has the final state, as vmrun does. It reads the state each second. When the time in `--timeout` ends first, hvrun stops with exit code 1 and writes the current state.
3. A soft reset always waits for the guest to turn off before it starts the virtual machine, also with `--timeout 0`. Then it uses the default time of 300 seconds.
4. `gui` and `nogui` do the same. Hyper-V does not open a console window when a virtual machine starts. To see the console, open the virtual machine in Hyper-VMware.
5. A soft stop or reset needs the shutdown integration service in the guest. Without it, use `hard`.

## 4. Snapshot commands

| Command | Function |
|---|---|
| `listSnapshots VM [showTree]` | Writes `Total snapshots: N`, then one name on each line, a parent before its children and older snapshots first. With `showTree`, each name has one tab for each level below the first snapshot. |
| `snapshot VM NAME` | Takes a snapshot of the current state. The name can have 100 characters or fewer. The virtual machine can be on. |
| `deleteSnapshot VM SNAPSHOT [andDeleteChildren]` | Deletes the snapshot. Without `andDeleteChildren`, Hyper-V merges it into its children and the children stay. With it, Hyper-V also deletes all the snapshots below it. |
| `revertToSnapshot VM SNAPSHOT` | Goes to the snapshot. The current state is lost. When the virtual machine is on, Hyper-V turns it off first. When the snapshot has a saved state, the virtual machine is then suspended. |

## 5. Clone and delete

| Command | Function |
|---|---|
| `clone VM FOLDER full\|linked [-snapshot=SNAPSHOT] [-cloneName=NAME]` | Makes a new virtual machine. `FOLDER` is a full path on the Hyper-V host. |
| `deleteVM VM` | Removes the virtual machine, its snapshots and its saved state, then deletes its virtual hard disks. |

Rules for `clone`:

1. Without `-cloneName`, the clone has the name of the last folder in `FOLDER`.
2. Without `-snapshot`, hvrun clones the current state. A linked clone of the current state makes a snapshot of the source with the name `Linked clone: NAME`. Do not delete this snapshot while the clone exists. A full clone of a virtual machine that is not off makes a temporary snapshot and removes it.
3. The clone is off and has new MAC addresses, as a clone from the Clone wizard.

Rules for `deleteVM`:

1. The virtual machine must be `poweredOff` or `suspended`.
2. hvrun does not ask a question, because scripts cannot answer it.
3. A disk that another virtual machine uses, for example the parent of a linked clone, is kept. hvrun writes a warning.
4. When a disk cannot be deleted, the virtual machine is removed, and hvrun stops with exit code 1 and writes the path of the disk.
5. The template mode of the application is a setting of the application. hvrun does not read it, so `deleteVM` also deletes a template.

## 6. Guest commands

The virtual machine must be `poweredOn`. `captureScreen` also accepts `paused`.

| Command | Method | Guest account | Guest | Remote host (`-h`) |
|---|---|---|---|---|
| `captureScreen VM FILE` | Hyper-V display picture | No | All | Yes |
| `getGuestIPAddress VM [-wait]` | Data exchange integration service | No | With integration services | Yes |
| `copyFileFromHostToGuest VM HOSTFILE GUESTFILE` | Guest Service Interface | No | Windows, or Linux with the hv_fcopy daemon | Yes |
| `copyFileFromGuestToHost VM GUESTFILE HOSTFILE` | PowerShell Direct | Yes | Windows 10, Windows Server 2016 or later | No |
| `runProgramInGuest VM [-noWait] PROGRAM [ARGUMENTS]` | PowerShell Direct | Yes | Windows 10, Windows Server 2016 or later | No |

Rules:

1. Commands that do not need a guest account accept `-gu` and `-gp` and ignore them.
2. `captureScreen` writes a PNG file on this computer, in the current display size. Hyper-V gives 16-bit color.
3. `getGuestIPAddress` writes one address. IPv4 comes before IPv6. An address that starts with `169.254.` means that no DHCP server answered. It comes last, and `-wait` does not accept it. `-wait` uses the time in `--timeout`. With `--timeout 0`, it uses 300 seconds.
4. The copy commands copy one file. Give the full name of the new file. An existing file is replaced. `copyFileFromHostToGuest` turns on the Guest Service Interface of the virtual machine if it is off, and it stays on.
5. `runProgramInGuest` needs the full path of the program. All the parameters after the path go to the program. hvrun waits until the program ends, then writes its standard output and standard error. `--timeout` does not apply.
6. When the program gives an exit code other than 0, hvrun writes `Error: Guest program exited with non-zero exit code: N` and stops with exit code 1.
7. With `-noWait`, hvrun stops when the program has started. It does not write the output.
8. The program has no window on the guest desktop and no standard input. hvrun does not accept the vmrun options `-interactive` and `-activeWindow`.

## 7. Other commands and output

| Command | Output |
|---|---|
| `list` | `Total running VMs: N`, then one name on each line. Running means all states except off, suspended and unknown. Thus a paused virtual machine is running, as in vmrun. |
| `listAll` | `Total VMs: N`, then one line for each virtual machine: the GUID, the state and the name, with a tab between them. |
| `getState VM` | One word: `poweredOn`, `poweredOff`, `suspended`, `paused`, `starting`, `shuttingDown`, `stopping`, `suspending`, `pausing`, `resuming` or `unknown`. |

The other commands write nothing when they are done. Results go to the standard output. Errors go to the standard error as one line that starts with `Error: `.

## 8. Exit codes

| Code | Meaning |
|---|---|
| 0 | The command is done. |
| 1 | The command failed: the virtual machine or snapshot does not exist, the state does not allow the operation, the host refused the operation, the time ended, or Ctrl+C stopped the command. |
| 2 | The command line is not correct: a flag, a command, a keyword or the number of parameters. hvrun did not connect to the host. |

## 9. Differences from vmrun

| vmrun | hvrun |
|---|---|
| The virtual machine is the path of a `.vmx` file. | The virtual machine is its name or its GUID. |
| Host types `ws`, `server`, `player`, `fusion`, `esx`. | Only Hyper-V. `-T hyperv` is accepted. |
| Errors give exit code 255. | Errors give exit code 1, and usage errors give exit code 2. |
| `clone` gives the path of the new `.vmx` file. | `clone` gives the folder of the new virtual machine. |
| `runProgramInGuest` does not write the output of the program. | The output goes to the standard output and the standard error. |
| Other guest commands (`runScriptInGuest`, `listProcessesInGuest`, `fileExistsInGuest` and others) and `-vp`. | Not available in this version. To run a script, use `runProgramInGuest` with the interpreter. |
| No `listAll` or `getState`. | `listAll` and `getState` are added for scripts. |

## 10. Design

| Part | Location | Function |
|---|---|---|
| Entry point | `src/HyperVmware.Cli/Program.cs` | Makes the WMI services for the host and runs `CliRunner`. Ctrl+C stops the command. |
| Runner | `Core/CliRunner.cs` | Parses the command line with `CliArguments`, connects, runs the command and changes errors to exit codes. |
| Command classes | `Commands` | `CliCommand` checks the parameters and keywords. `VmCommandBase` finds the virtual machine. `SnapshotCommandBase` also finds the snapshot. `PowerCommand` does all power commands from a table of keywords and operations. `GuestAccountCommandBase` checks the guest account. `CommandCatalog` has all commands. |
| Look-up | `Core/VmResolver.cs`, `Core/SnapshotResolver.cs` | Find a virtual machine by GUID or name, and a snapshot by GUID, name or path. The snapshot look-up uses `SnapshotTree` of the Snapshot Manager. |
| Services | `src/HyperVmware/Services` | `WmiHyperVService`, `WmiVmPowerService`, `WmiSnapshotService`, `WmiVmCloneService`, `WmiVmManageService` and `WmiGuestFileCopyService`. The project compiles these files directly. It does not reference the WPF project, so `hvrun.exe` is a console program without WPF. |
| Guest data | `Guest/IGuestInfoService.cs`, `Wmi/WmiGuestInfoService.cs` | Read the IP addresses and the display size. |
| Guest sessions | `Guest/PowerShellDirectSessionService.cs` | Runs Windows PowerShell with a constant script. The values and the guest password go through the standard input as Base64 JSON, not through the command line. The result comes back in the same form. `HyperVmware.Usb` has the process runner. |
| PNG files | `Core/PngEncoder.cs` | Writes the picture of `captureScreen`, because hvrun has no WPF. |
| Tests | `tests/HyperVmware.Cli.Tests` | Run the commands against a fake host in memory. They run on Linux and Windows. The guest session tests run the real scripts in PowerShell, with replacements for the session commands. |

Each command reads the virtual machine list one time, and a wait reads it one time each second. The look-ups are O(n) for n virtual machines or snapshots, and the snapshot tree is O(n log n). The time of a command is the time of the WMI calls.
