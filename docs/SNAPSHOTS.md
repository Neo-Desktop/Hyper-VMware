# Snapshots

This document gives the procedures for snapshots, and the design of the function. Hyper-V calls a snapshot a "checkpoint". This application uses the VMware word "snapshot".

## 1. Snapshot Manager

To open the Snapshot Manager, select a virtual machine and do one of these steps:

- Push Ctrl+M.
- Click VM > Snapshot > Snapshot Manager.
- Click the Snapshot Manager button on the toolbar.
- Click "Manage snapshots" on the summary page of the virtual machine.

The Snapshot Manager shows the snapshot tree from left to right:

| Node | Icon | Meaning |
|---|---|---|
| Root | Monitor, gray | The virtual machine before its first snapshot. |
| Snapshot | Camera, blue | One snapshot. A blue background shows the snapshot that the current state comes from. |
| You Are Here | Pin, green | The current state of the virtual machine. A green dashed line connects it to its snapshot. |

The first child of a node is in the same row as the node. Each other child starts a new branch in a new row below.

Select a node to see its details below the tree: a picture of the desktop, the name, the description and the time. Point to a node to see its tooltip. Right-click a node to see its commands.

## 2. Procedures

### 2.1 Take a snapshot

1. Click Take Snapshot. You can also click VM > Snapshot > Take Snapshot, or the camera button on the toolbar.
2. Type a name. The default name is "Snapshot N". The maximum length is 100 characters.
3. Type a description (optional).
4. Click Take Snapshot.

To take a snapshot of more than one virtual machine, select them with Ctrl+click or Shift+click, then click Take Snapshot. You type the name one time. Revert to Snapshot also acts on all selected virtual machines. See [MULTI-SELECT.md](MULTI-SELECT.md).

The new snapshot becomes the parent of "You Are Here". When the virtual machine is on, Hyper-V uses the checkpoint type of the virtual machine (production or standard).

### 2.2 Go to a snapshot

CAUTION: THE CURRENT STATE OF THE VIRTUAL MACHINE IS LOST. TO KEEP IT, TAKE A SNAPSHOT FIRST.

1. Select the snapshot.
2. Click Go To.
3. Click Yes.

When the virtual machine is on, the application turns it off first. After the operation, the virtual machine is in the state of the snapshot: saved (standard checkpoint) or off (production checkpoint).

### 2.3 Revert to the current snapshot

Revert goes back to the snapshot that "You Are Here" comes from. Click Revert in the Snapshot Manager, VM > Snapshot > Revert to Snapshot, or the revert button on the toolbar. The caution in 2.2 also applies.

### 2.4 Start a new branch

1. Select the snapshot where the branch starts.
2. Click Branch.
3. Type a name and a description, then click Take Snapshot.
4. Click Yes.

The virtual machine goes to the snapshot, and a new snapshot is taken there. The new snapshot is in a new row. The caution in 2.2 also applies.

### 2.5 Delete a snapshot

CAUTION: YOU CANNOT UNDO A DELETE.

- To delete one snapshot, select it and click Delete (or push Del). Hyper-V merges the disk changes of the snapshot into its children. The children stay.
- To delete a snapshot and all the snapshots below it, select it and click Delete with Children (or push Shift+Del).

Hyper-V merges the disk files in the background. The merge can continue after the snapshot is not in the tree.

### 2.6 Change the name or the description

1. Select the snapshot.
2. Change the name or the description below the tree.
3. Click Save.

### 2.7 Clone a snapshot

1. Select the snapshot.
2. Click Clone. You can also right-click the snapshot and click Clone.
3. The Clone wizard opens with "An existing snapshot" and this snapshot selected. Complete the wizard. See [CLONE.md](CLONE.md).

### 2.8 Export a snapshot as a new virtual machine

1. Select the snapshot.
2. Click Export. You can also right-click the snapshot and click Export.
3. Type the export folder, or click Browse.
4. Click Export.

The export has the configuration and the disks of the snapshot, as a virtual machine with no snapshots. To make the new virtual machine, click File > Import Virtual Machine and select the export folder. See [EXPORT-IMPORT.md](EXPORT-IMPORT.md).

### 2.9 Snapshots of a template

When template mode is on, Delete and Delete with Children are not available, and the Snapshot Manager tells why. Linked clones can use the snapshot disks. See [TEMPLATES.md](TEMPLATES.md).

## 3. Limits

- AutoProtect (automatic snapshots at an interval) is not available. Hyper-V automatic checkpoints show in the tree as usual snapshots.
- The tree does not show recovery checkpoints that backup software makes. The children of a recovery checkpoint show below its nearest shown ancestor.

## 4. Design

### 4.1 Classes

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
| `ViewModels/Snapshots/ISnapshotTransfers` | Clone and Export of one snapshot. `MainWindow.Snapshots.cs` opens the Clone wizard and the Export dialog on top of the Snapshot Manager. The snapshot goes as a `VmSnapshotInfo` with the WMI InstanceID ("Microsoft:&lt;GUID&gt;"), because the clone and export services use that ID. |
| `Views/Snapshots/SnapshotManagerWindow` | The window. The tree is a `ListBox` on a `Canvas`, with the lines in an `ItemsControl` below it. |
| `Services/Wmi/WmiThumbnails` | Shared WMI helper. The virtual machine list and the snapshot service use the same thumbnail code. Queries use `WmiSession.Query` and `WmiSession.First`. |

### 4.2 Layout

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

### 4.3 WMI calls

| Operation | WMI |
|---|---|
| Read | One query: `Msvm_VirtualSystemSettingData WHERE VirtualSystemIdentifier = '<vm>'`. The realized settings give the current checkpoint in `Parent`. Each `Microsoft:Hyper-V:Snapshot:*` item is a checkpoint; `Snapshot:Realized` is a usual checkpoint and the other types are recovery checkpoints. |
| Take | `Msvm_VirtualSystemSnapshotService.CreateSnapshot` (`SnapshotType` = 2, full). The new ID comes from `ResultingSnapshot`, or else from `Parent` of the realized settings. Then the name and the description are set with `ModifySystemSettings`. |
| Go to, revert | `Msvm_ComputerSystem.RequestStateChange(3)` when the virtual machine is not off or saved, then `ApplySnapshot`. |
| Delete | `DestroySnapshot` (one checkpoint) or `DestroySnapshotTree` (with children). |
| Rename | `Msvm_VirtualSystemManagementService.ModifySystemSettings` with `ElementName` and `Notes`. |
| Picture | `GetVirtualSystemThumbnailImage` with the checkpoint settings. |

`WmiMethodRunner` waits for each job (return value 4096) and gives the `Msvm_Error` text when a job fails.

### 4.4 Tests

`tests/HyperVmware.Tests/Snapshots` has tests for the tree and the layout, the WMI text helpers, the demo service and the view model. These tests do not use WMI or a window. They use the demo service and fixed answers to the questions.
