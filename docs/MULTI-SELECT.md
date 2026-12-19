# Multiple Selection

You can select more than one virtual machine in the Home list and in the library tree, as in VMware Workstation. The power and snapshot commands then act on all selected virtual machines. The selected virtual machines can be on different hosts.

![The Home list with three selected virtual machines](images/home-multi-select.png)

## 1. Procedures

### 1.1 Select more than one virtual machine

| Action | Result |
|---|---|
| Click | Selects one virtual machine. In the library, its tab opens. |
| Ctrl+click | Adds the virtual machine to the selection, or removes it. No tab opens. |
| Shift+click | Selects all virtual machines from the last clicked virtual machine to this one. In the library, the range includes only the virtual machines of expanded nodes. |
| Ctrl+A (Home list) | Selects all virtual machines. |

The Home list and the library tree show the same selection. The library tree marks each selected virtual machine with the selection color. The status bar shows the number of selected virtual machines, for example "3 virtual machines selected".

When you open a virtual machine tab, the selection changes to that virtual machine only.

### 1.2 Power on or power off the selected virtual machines

Use the toolbar, VM > Power, or right-click one of the selected virtual machines and point to Power.

- A virtual machine whose state does not accept the command does not change. For example, Power On does not change a running virtual machine.
- Power Off and Reset ask you to confirm one time for all virtual machines.
- The status bar shows the progress. At the end, a message shows the virtual machines that gave an error.

### 1.3 Take or revert snapshots of the selected virtual machines

- **Take Snapshot:** Type the name and the description one time. Each selected virtual machine gets a snapshot with that name.
- **Revert to Snapshot:** Confirm one time. Each virtual machine goes back to its own current snapshot. A virtual machine without a snapshot does not change, and the message at the end shows its name.

CAUTION: REVERT TO SNAPSHOT DELETES THE CURRENT STATE OF EACH SELECTED VIRTUAL MACHINE. TAKE A SNAPSHOT FIRST TO KEEP IT.

The Snapshot Manager shows one virtual machine. It is not available when more than one virtual machine is selected.

### 1.4 Use a context menu

When you right-click a selected virtual machine, the Power and Snapshot commands act on all selected virtual machines. When you right-click a virtual machine that is not selected, the commands act on that virtual machine only. The other commands of the context menu (for example Settings, Rename and Delete from Disk) always act on one virtual machine.

## 2. Design

| Part | File | Function |
|---|---|---|
| Selection model | `Library/VmSelection.cs` | Keeps the selected items in order, with an anchor for Shift+click. `Resolve` gives the targets of a command. It does not use WPF. |
| Group runner | `Library/GroupOperation.cs` | Runs one operation on all members, 4 at the same time. It gives the completed, skipped and failed members in member order. |
| View model | `ViewModels/MainViewModel.cs` | `Selection`, `SelectionText` and `ResolveTargets`. Each change sets `VmItemViewModel.IsMultiSelected`. |
| Window | `MainWindow.Selection.cs` | Links the Home list to the selection, and does Ctrl+click and Shift+click in the library tree. |
| Commands | `MainWindow.Power.cs`, `MainWindow.Snapshots.cs` | Use `TargetVms` for the targets. With more than one target, they use `GroupOperation`. |

Team and folder power (`MainWindow.Teams.cs`) and the power of a selection use one method, `RunPowerBatchAsync`, for the confirmation, the busy state, the progress and the error message. `TeamPowerResult` is a subclass of `GroupResult`. A team uses its start order and runs one member after the other. A selection has no order, so its members run in parallel.

### 2.1 Performance

`tools/LibraryBenchmark` measures the selection and the group runner (Release build, .NET 8, cloud VM):

| Operation | Mean time |
|---|---|
| Shift+click range over 5000 virtual machines | 0.59 ms |
| Ctrl+A over 5000 virtual machines | 0.53 ms |
| Targets of a command | 0.004 ms |
| 16 operations of 25 ms, one after the other | 448 ms |
| 16 operations of 25 ms, 2 at the same time | 224 ms |
| 16 operations of 25 ms, 4 at the same time | 112 ms |
| 16 operations of 25 ms, 8 at the same time | 56 ms |

The time of a group operation decreases with each parallel operation, because the client only waits for the host. The host does the work. Thus the limit is the load on the host, not the client. The application uses 4 (`GroupOperation.DefaultParallelism`), so that a large selection does not start too many jobs on one host at the same time.

### 2.2 Tests

- `tests/HyperVmware.Library.Tests/VmSelectionTests.cs`: click, Ctrl+click, Shift+click, the marks and the command targets.
- `tests/HyperVmware.Library.Tests/GroupOperationTests.cs`: the result order, the errors, the parallel limit and the stop.
