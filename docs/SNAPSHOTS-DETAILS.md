# Snapshots: Design

This document gives the design of the snapshot function, of AutoProtect and of the snapshot actions at power off. For the procedures, see [SNAPSHOTS.md](SNAPSHOTS.md).

## 1. Classes

| Class | Function |
|---|---|
| `Models/Snapshots/VmSnapshot` | One checkpoint as the host gives it, and `VmSnapshotList`: all the checkpoints of a virtual machine and the current checkpoint. |
| `Models/Snapshots/SnapshotTree` | Builds the tree and its grid layout from a `VmSnapshotList`. It has no WPF or WMI code. |
| `Services/Snapshots/ISnapshotService` | The operations: read, take, apply, branch, delete, rename and picture. |
| `Services/Snapshots/SnapshotServiceBase` | Template method base class. It checks the arguments and the name, changes unexpected errors to `HyperVServiceException`, and makes `BranchAsync` from `ApplyAsync` and `TakeAsync`. |
| `Services/Snapshots/WmiSnapshotService` | The Hyper-V implementation (WMI). |
| `Services/Snapshots/DemoSnapshotService` | Keeps sample checkpoints in memory and changes them as Hyper-V does. The application uses it with `--demo`. |
| `ViewModels/Snapshots/SnapshotManagerViewModel` | The tree, the selection, the details and the commands. The main window also uses it without a window for the VM > Snapshot menu. |
| `ViewModels/Snapshots/ISnapshotPrompts` | The questions to the user. `Views/Snapshots/DialogSnapshotPrompts` shows WPF dialogs. The unit tests give fixed answers. |
| `ViewModels/Snapshots/ISnapshotTransfers` | Settings, Clone and Export of one snapshot. `MainWindow.Snapshots.cs` opens the settings dialog, the Clone wizard and the Export dialog on top of the Snapshot Manager. The snapshot goes as a `VmSnapshotInfo` with the WMI InstanceID ("Microsoft:&lt;GUID&gt;"), because the clone and export services use that ID. |
| `Views/Snapshots/SnapshotManagerWindow` | The window. The tree is a `ListBox` on a `Canvas`, with the lines in an `ItemsControl` below it. |
| `Models/Snapshots/AutoProtect` | `AutoProtectSettings`, and `AutoProtectRules`: the marker, the names, the validation and the plan for one virtual machine. It has no WPF or WMI code. |
| `Services/Snapshots/AutoProtectScheduler` | Does the AutoProtect work that is due for the running virtual machines, one virtual machine at a time. |
| `Services/Snapshots/AutoProtectStore` | `IAutoProtectStore`, the JSON file store and the memory store (demo mode and tests). |
| `Services/Settings/LocalSettingsServiceBase<T>` | The base class of the decorators of `IVmSettingsService`. A decorator adds settings from a store on this computer to the settings that the host gives. `AutoProtectSettingsService` and `PowerOffSettingsService` derive from it. |
| `Models/Snapshots/PowerOff` | `PowerOffSettings`, `PowerOffWatch` and `PowerOffRules`: the texts, the names and the snapshot that a revert uses. |
| `Services/Snapshots/PowerOffMonitor` | Finds each power off and does the action. It has no WPF code. |
| `Views/Snapshots/PowerOffDialog` | The question after a power off. It does not block the application. |
| `Services/Wmi/WmiThumbnails` | Shared WMI helper. The virtual machine list and the snapshot service use the same thumbnail code. Queries use `WmiSession.Query` and `WmiSession.First`. |

## 2. Layout

`SnapshotTree.Build` does these steps:

1. Put the checkpoints in a dictionary by ID. Keep the parent of each recovery checkpoint in a second dictionary.
2. Connect each checkpoint to its nearest shown ancestor. When the parent is missing, connect it to the root.
3. Connect "You Are Here" to the current checkpoint, or to the root.
4. Do a depth-first walk with a stack (not recursion). Sort the children by time; "You Are Here" is always last. The column is the depth. The first child gets the row of its parent. Each other child gets the next free row.
5. If bad host data has a loop of parent links, cut the loop at its oldest checkpoint and put that checkpoint below the root.

The time is O(n log n) for n checkpoints. Benchmark (synthetic random trees, Release build, one core, outside CI):

| Checkpoints | `SnapshotTree.Build` | Parent search with a list scan (O(n²)), for comparison |
|---|---|---|
| 50 (the Hyper-V maximum) | 0.02 ms | 0.7 ms |
| 1,000 | 0.4 ms | 2.1 ms |
| 10,000 | 6.8 ms | 266 ms |
| 100,000 | 90 ms | not measured |

## 3. WMI calls

| Operation | WMI |
|---|---|
| Read | One query: `Msvm_VirtualSystemSettingData WHERE VirtualSystemIdentifier = '<vm>'`. The realized settings give the current checkpoint in `Parent`. Each `Microsoft:Hyper-V:Snapshot:*` item is a checkpoint; `Snapshot:Realized` is a usual checkpoint and the other types are recovery checkpoints. |
| Take | `Msvm_VirtualSystemSnapshotService.CreateSnapshot` (`SnapshotType` = 2, full). The new ID comes from `ResultingSnapshot`, or else from `Parent` of the realized settings. Then the name and the description are set with `ModifySystemSettings`. |
| Go to, revert | `Msvm_ComputerSystem.RequestStateChange(3)` when the virtual machine is not off or saved, then `ApplySnapshot`. |
| Delete | `DestroySnapshot` (one checkpoint) or `DestroySnapshotTree` (with children). |
| Rename | `Msvm_VirtualSystemManagementService.ModifySystemSettings` with `ElementName` and `Notes`. |
| Settings | `IVmSettingsService.GetSnapshotSettingsAsync` reads the `Msvm_VirtualSystemSettingData` of the checkpoint with the same code as the current settings. `VmHardwareSettings.SnapshotName` makes each page of the dialog read-only. |
| Picture | `GetVirtualSystemThumbnailImage` with the checkpoint settings. |

`WmiMethodRunner` waits for each job (return value 4096) and gives the `Msvm_Error` text when a job fails.

## 4. AutoProtect

### 4.1 Settings

Hyper-V has no AutoProtect, so Hyper-VMware keeps the settings on this computer: `%LOCALAPPDATA%\HyperVmware\AutoProtect\<host>\<vm id>.json`. `AutoProtectStore` derives from `VmJsonFileStore<T>`, the same base class as the display settings store.

`VmHardwareSettings.AutoProtect` holds the settings in the settings dialog. `VmSettingsServiceFactory` wraps each settings service in `AutoProtectSettingsService`:

1. `GetSettingsAsync` reads the host settings, then adds the AutoProtect settings from the store.
2. `ApplyAsync` applies the host changes first. Then it saves the AutoProtect settings when they changed. When the host changes fail, the AutoProtect settings do not change.

The host services ignore `AutoProtect`, and `VmSettingsChangePlan` does not compare it. `VmSettingsDialogViewModel.HasChanges` compares it, so that Apply saves a change of AutoProtect only.

### 4.2 Which snapshots are AutoProtect snapshots

AutoProtect finds its snapshots with the first line of the description: `[AutoProtect]`. The host keeps the description, so this works after a restart, on a different computer and after an export. A recovery checkpoint is never an AutoProtect snapshot.

### 4.3 Plan

`AutoProtectRules.Plan` decides the work for one virtual machine:

1. The last AutoProtect time is the newest creation time of the AutoProtect snapshots. When there is none, a snapshot is due now.
2. A snapshot is due when the interval has passed since the last AutoProtect time.
3. After the new snapshot, the virtual machine must have the maximum number of AutoProtect snapshots or fewer. The plan deletes the oldest AutoProtect snapshots above that number.
4. When the virtual machine has 50 checkpoints, the plan deletes first and then takes. When there is no AutoProtect snapshot to delete, the plan does nothing.
5. When the host clock is fast (a snapshot time after now), the plan uses the time when this process took the last snapshot.

The plan reads the list one time and sorts only the AutoProtect snapshots: O(n + k log k) for n snapshots and k AutoProtect snapshots.

### 4.4 Scheduler

`App.AutoProtect` starts a `DispatcherTimer` with an interval of one minute. At each tick, it gives the running virtual machines of the connected hosts to `AutoProtectScheduler.RunDueAsync`:

- The scheduler keeps the next due time of each virtual machine in memory. A tick reads the snapshot list of a virtual machine only when a snapshot can be due, or when the settings changed. With the daily interval, the host gets one query each day for each virtual machine.
- The scheduler takes the snapshot first and then deletes the old snapshots, so that a failed take does not remove a snapshot.
- The scheduler does not operate for a virtual machine in template mode (`AutoProtectTarget.IsTemplate`). A delete merges a snapshot disk into its child, and a linked clone can use that disk.
- The virtual machines run one after the other. A tick that starts while the last tick runs does nothing.
- After an error, the scheduler waits 10 minutes before it tries the same virtual machine again. The status bar shows the error until a tick has no error.
- After a new snapshot or a delete, the virtual machine list refreshes.

The scheduler uses `ISnapshotService`, so it works with the WMI service and the demo service without changes.

## 5. Snapshot actions at power off

### 5.1 Settings

`PowerOffStore` keeps the setting in `%LOCALAPPDATA%\HyperVmware\PowerOff`. `PowerOffWatchStore` keeps one flag in `%LOCALAPPDATA%\HyperVmware\PowerOffWatch`: the virtual machine was on, and its power off is not processed. The two stores are separate, so that the dialog and the monitor do not write the same file. Each store implements `IVmStore<T>`. `MemoryVmStore<T>` replaces them in demo mode and in the tests.

### 5.2 Find a power off

`MainViewModel.Refreshed` occurs after each read of the hosts (5 seconds, or immediately after an operation). `App.PowerOff` then gives the states of the connected hosts to `PowerOffMonitor.ObserveAsync`:

| Last state | New state | Monitor |
|---|---|---|
| Any | On, paused or changing | Remembers that the virtual machine is on. Writes the flag when the setting has an action. |
| On | Suspended | Waits. A later off state is a power off. |
| On | Off | Waits 3 seconds, then does the action. |
| On (last read more than 2 minutes ago, or before a restart of the application) | Off | A missed power off. A revert asks the user. |
| Off, not processed | On | Stops the action and closes the question. |
| Off, processed | Off | Nothing. |

The wait of 3 seconds ignores a virtual machine that is off for a moment, for example while it moves to a different host. During the wait, `IsHolding` is true and the window does not accept a start.

### 5.3 Protection of the data

- `ISnapshotService.ApplyWhenOffAsync` reads the state from the host and gives an error when the virtual machine is not off. It never turns off a virtual machine, unlike `ApplyAsync`. Hyper-V also refuses `ApplySnapshot` for a virtual machine that is on.
- `SnapshotServiceBase.ReplacingState` and `ReplacedState` tell the monitor that the user goes to a snapshot. That operation turns the virtual machine off, but the monitor must not change the selected state. The monitor ignores the reads until 10 seconds after the operation, because a read can be old.
- The flag stays until the action is complete. If the application closes before that, the next start asks.
- After an error, the monitor tries again after 10 seconds, three times in total. Hyper-V can refuse a revert while it merges an automatic checkpoint.

### 5.4 Automatic checkpoints

The snapshot read uses `IsAutomaticSnapshot` of `Msvm_VirtualSystemSettingData` (Windows 10 version 1709 and later). The query gets all the properties, because a query that names this property fails on older hosts.

### 5.5 Speed

One call of `ObserveAsync` for running virtual machines with files on the disk (synthetic load, Release build, one Linux container, outside CI):

| Virtual machines | No setting file | One setting file each |
|---|---|---|
| 50 | 0.14 ms | 0.33 ms |
| 500 | 1.3 ms | 3.2 ms |

## 6. Tests

`tests/HyperVmware.Tests/Snapshots` has tests for the tree and the layout, the WMI text helpers, the demo service and the view model. These tests do not use WMI or a window. They use the demo service and fixed answers to the questions.

`tests/HyperVmware.AutoProtect.Tests` has tests for the AutoProtect rules, the scheduler (with a fake snapshot service and a clock that the tests set) and the store, and for the rules, the monitor and the stores of the actions at power off. These tests run on Linux. `tests/HyperVmware.Tests/AutoProtectSettingsTests.cs` has tests for the settings page and the decorator.
