# Teams and Group Power

This document is written in ASD-STE100 Simplified Technical English. It gives the details of teams and group power operations. For the overview, see [USER-GUIDE.md](USER-GUIDE.md) section 4.24. For the library folders and tags, see [LIBRARY.md](LIBRARY.md).

## 1. Function

A team is a group of virtual machines that power on and power off together, as a team in VMware Workstation. A team is a library folder with team settings. The members of the team are the virtual machines in the folder and in its subfolders.

You can also power on or power off these groups without team settings:

| Group | Members | Order |
|---|---|---|
| Team (folder with team settings) | The virtual machines in the folder and its subfolders | The start order of the team, then the other members in name order. The team waits the start delay between two starts. |
| Folder | The virtual machines in the folder and its subfolders | Name order, with no delay |
| Host | All the virtual machines of the host | Name order, with no delay |
| Tag | The virtual machines with the tag | Name order, with no delay |

The team icon is a group of people. Hold the pointer on a team to see its start delay.

## 2. Procedures

### 2.1 Make a team

1. Make a folder and move the virtual machines into it. See [LIBRARY.md](LIBRARY.md).
2. Right-click the folder, then click Team Settings.
3. Select "Make this folder a team".
4. Type the delay between starts, in seconds (0 to 600). The default is 10 seconds.
5. Put the members in start order. Select a member, then click Move Up or Move Down. Put the servers first, for example a domain controller or a database, so that they are ready before their clients start.
6. Click OK.

To make the team a usual folder again, clear "Make this folder a team".

### 2.2 Power on or power off a group

1. Right-click the team, the folder, the host or the tag in the library.
2. Point to Power. Each command shows the number of members that accept it.
3. Click the command.

| Command | Order | Delay |
|---|---|---|
| Power On | Start order | The start delay, between two members that start |
| Shut Down Guests | Opposite order | None |
| Suspend | Opposite order | None |
| Power Off | Opposite order | None |

The opposite order stops the clients before their servers. A member whose state does not accept the command is skipped, for example a member that runs already during Power On. Power Off asks you to confirm, because the guests can lose data.

The status bar shows the progress, for example "Lab: Powering on Web01 (2 of 4)". If a member gives an error, the group continues with the next member. At the end, a message shows all the errors.

## 3. Data storage

The team settings are in the library file of the host (`%LOCALAPPDATA%\HyperVmware\Library\<host>.json`), on the `Team` property of the folder:

```json
{
  "Id": "3f2a...",
  "Name": "Lab",
  "ParentId": null,
  "Team": { "StartDelaySeconds": 10, "StartOrder": [ "GUID-1", "GUID-2" ] }
}
```

A folder without `Team` is a usual folder. Files of earlier versions have no `Team` property, so they open without a change. When the file is read, the library clamps the delay to 0 to 600 seconds and removes empty and duplicate GUIDs from the start order.

## 4. Design

| Class | Function |
|---|---|
| `LibraryTeam` (`Library/LibraryTeam.cs`) | The team settings: the start delay and the start order. `Normalize` makes a clean copy. |
| `VmLibrary` (`Library/VmLibrary.Teams.cs`) | `SetTeam`, `GetTeam`, `IsTeam`, `FindTeamOf`, `GetGroupMembers` (members in start order), `GetTagMembers`, `TransferEntry` (library data after a migration) and `Forget`. |
| `TeamPower` (`Library/TeamPower.cs`) | `Plan` makes the steps of a group power operation with the rules of section 2.2. `RunAsync` runs the steps one at a time, waits the delays, continues after an error and gives a `TeamPowerResult`. The delay function is a parameter, so the tests do not wait. |
| `TeamSettingsViewModel`, `TeamSettingsDialog` | The Team Settings dialog. |
| `LibraryViewModel.GetGroup` | Gives the `LibraryGroup` (members, delay, team or not) of a host, folder or tag node. |
| `MainWindow.Teams.cs` | Fills the Power submenu when it opens, runs the group operation through `IVmPowerService` and shows the progress in `MainViewModel.ActivityText`. |

The classes in `src/HyperVmware/Library` do not use WPF. The unit tests in `tests/HyperVmware.Library.Tests` run on Linux and Windows.

### 4.1 Performance

`tools/LibraryBenchmark` measures the team operations with 5000 virtual machines in 500 folders (Release build, mean of 20 runs):

| Operation | Time |
|---|---|
| Team members (639 members) | 1.4 ms |
| Tag members | 0.8 ms |
| Power plan (639 members) | 0.04 ms |
| Find a folder by its path | 0.05 ms |

The application computes the members only when the Power submenu opens, so the cost does not change the refresh time.

## 5. Limits

- A team has the virtual machines of one host only, because the library of each host is separate.
- The team does not have LAN segments. Use the Virtual Network Editor to make a private switch for the team.
- A stop of the application during a group operation stops the operation. The members that are complete keep their new state.
