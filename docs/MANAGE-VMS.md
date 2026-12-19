# Rename, Delete and Upgrade a Virtual Machine

This document gives the procedures to rename a virtual machine, to delete a virtual machine from the disk and to upgrade its configuration version, the context menu of a virtual machine, and the design of these functions.

## 1. The context menu of a virtual machine

Right-click a virtual machine in the library or in the Home list. The commands apply to the virtual machine that you right-clicked, also when a different tab is open.

| Item | Function |
|---|---|
| Open | Opens the tab of the virtual machine. |
| Power | Power On, Shut Down Guest, Suspend, Power Off and Reset. See the [User Guide](USER-GUIDE.md#422-power-on-suspend-or-power-off-a-virtual-machine). |
| Snapshot | Take Snapshot, Revert to Snapshot and Snapshot Manager. See [SNAPSHOTS.md](SNAPSHOTS.md). |
| Capture Screen | Saves a picture of the guest screen as a PNG file. |
| Move to Folder | Moves the virtual machine to a library folder. |
| Edit Tags | Changes the tags of the virtual machine. |
| Rename (F2) | Gives a new name to the virtual machine. See section 2. |
| Manage > Clone | Opens the Clone Virtual Machine Wizard. See [CLONE.md](CLONE.md). |
| Manage > Template Mode | Turns template mode on or off. A template cannot be deleted. See [TEMPLATES.md](TEMPLATES.md). |
| Manage > Delete from Disk (Del) | Removes the virtual machine and deletes its disks. See section 3. |
| Manage > Resource Metering | Shows the resource use over time. See [RESOURCE-METERING.md](RESOURCE-METERING.md). |
| Manage > Upgrade Configuration Version | Gives the virtual machine the newest configuration version of its host. See section 3.2. |
| Remote Console Access | Shows the Remote Desktop and VNC access of the virtual machine. |
| Settings (Ctrl+D) | Opens the Virtual Machine Settings dialog. |

A command that the virtual machine cannot do in its state is not available. For example, Delete from Disk is not available when the virtual machine is on.

## 2. Rename a virtual machine

1. Select the virtual machine in the library or in the Home list, and push F2. You can also right-click the virtual machine and click Rename, click VM > Manage > Rename, or click "Rename this virtual machine..." on its tab.
2. Type the new name. The name must not be empty, must have 100 characters or less and must not have control characters (for example a tab).
3. Click OK.

The virtual machine can be on. The application removes the spaces at the start and at the end of the name. The files and the folder of the virtual machine do not change.

## 3. Delete a virtual machine from the disk

> **WARNING:** You cannot undo Delete from Disk. Make an export or a full clone first when you possibly need the virtual machine again.

1. Turn off or suspend the virtual machine.
2. Select the virtual machine in the library or in the Home list, and push Delete. You can also right-click the virtual machine and click Manage > Delete from Disk, or click VM > Manage > Delete from Disk.
3. Read the message, then click Yes.

The application does these steps:

1. It reads the virtual hard disks of the virtual machine and of all its snapshots.
2. It reads the disks of all the other virtual machines on the host, and the parent disks of their differencing disks.
3. It removes the virtual machine from Hyper-V. Hyper-V removes the configuration, the snapshots and the saved state.
4. It deletes each disk of step 1 that is not in step 2.
5. It removes the folder and the tags of the virtual machine from the library.

### 3.1 Disks that are kept

The application does not delete a disk that another virtual machine needs:

- A disk that another virtual machine has, for example a shared disk (`.vhds`).
- A parent disk of a linked clone. A linked clone uses a snapshot disk of its source as its parent (see [CLONE.md](CLONE.md)).

The application also does not delete these files:

- ISO files of DVD drives.
- The parent of a disk of the deleted virtual machine when the deleted virtual machine does not have that parent, for example a template disk.
- The folder of the virtual machine. Hyper-V often keeps the configuration of many virtual machines in one folder.

When disks are kept, or a disk cannot be deleted, a message gives the paths. Delete the files on the host if you do not need them.

### 3.2 Upgrade the configuration version

A virtual machine that you made on an older version of Hyper-V keeps its old configuration version. With an old version, some features are not available, for example hot add of memory or a virtual TPM on some hosts. The General page of the settings dialog shows the version.

> **WARNING:** You cannot undo the upgrade. After the upgrade, hosts with an older version of Hyper-V cannot run or import the virtual machine.

1. Shut down the virtual machine, or suspend it.
2. Right-click the virtual machine and click Manage > Upgrade Configuration Version. You can also click VM > Manage > Upgrade Configuration Version.
3. Read the message, then click Yes.

A message gives the new version. When the virtual machine already has the newest version of its host, the message tells you this.

## 4. Troubleshooting

| Message | Cause | Remedy |
|---|---|---|
| "Type a name for the virtual machine." or "The name must have 100 characters or less." | The name is not correct. | Type a different name. |
| "Cannot delete the virtual machine: Remove the virtual machine failed: ..." | Hyper-V cannot remove the virtual machine. For example, it is in a state change, or a backup uses it. | Wait for the state change, then try again. |
| "These disks could not be deleted." | A different program uses the disk, or your account cannot delete the file. | Close the program, then delete the file on the host. |
| "Cannot upgrade the configuration version: ..." | The virtual machine is not off or saved, or the host cannot upgrade it. | Shut down the virtual machine, then try again. |

## 5. Design

### 5.1 Classes

| Class | Function |
|---|---|
| `Manage/VmManageRules` | The pure rules: the states that accept Delete from Disk and Upgrade Configuration Version (off and suspended), the name check and the upgrade message. |
| `Manage/VmDiskCleanupPlan` | The pure disk choice. It walks the parent chain of each disk of the other virtual machines one time, and splits the disks of the deleted virtual machine into "delete" and "keep". |
| `Manage/VmDeleteResult` | The deleted, kept and failed files, and the text for the user. |
| `IVmManageService` | The interface: `RenameAsync`, `DeleteAsync` and `UpgradeConfigurationAsync`. |
| `VmManageServiceBase` | Checks the GUID and the name, and changes unexpected errors to `HyperVServiceException` through `ServiceGuard`. A subclass does only the hypervisor work. |
| `WmiVmManageService` | The WMI implementation (see 5.2). |
| `DemoVmManageService` | Changes the sample list of `DemoHyperVService` for `--demo`. |
| `MainWindow.Manage` | The routed commands `RenameVmCommand`, `DeleteVmCommand` and `UpgradeVmCommand`, the keys F2 and Delete, the command target of the context menu, and `RunVmOperationAsync`, which the power commands also use. |

The `Manage` folder does not use WPF or WMI. The test project `tests/HyperVmware.Manage.Tests` compiles its files directly and runs on Linux.

### 5.2 WMI calls

| Step | Call |
|---|---|
| Rename | `Msvm_VirtualSystemManagementService.ModifySystemSettings` with a new `ElementName` on the `Msvm_VirtualSystemSettingData` of the virtual machine. |
| Own disks | `Msvm_VirtualSystemSettingData WHERE VirtualSystemIdentifier = <GUID>` (the current settings and each snapshot), then the associated `Msvm_StorageAllocationSettingData` with `ResourceType = 31`. |
| Other disks | All `Msvm_StorageAllocationSettingData` with `ResourceType = 31` that are not in the own disks (compared by `InstanceID`). |
| Parent disks | `Msvm_ImageManagementService.GetVirtualHardDiskSettingData`, property `ParentPath`. Each path is read one time at most. |
| Remove | `Msvm_VirtualSystemManagementService.DestroySystem`. |
| Upgrade | `Msvm_VirtualSystemManagementService.UpgradeSystemVersion` with the `Msvm_ComputerSystem` path and the `Msvm_VirtualSystemSettingData` text. Then the service reads `Version` again. |
| Delete files | `File.Delete` for this computer and for network paths, `CIM_DataFile.Delete` for a remote host. A file that is in use gets two more attempts, with 500 ms between them. |

### 5.3 Command target of the context menu

A context menu is not in the visual tree of the window. A routed command from a context menu thus starts at the element that has the keyboard focus, which is not always the clicked item. When the virtual machine context menu opens, `OnVmContextMenuOpened` sets the `CommandTarget` of each command item to the clicked library or list item. `TargetVm` then gives the data item of that element. Click handlers (for example Clone and Settings) use the data item of the menu item, which is the same virtual machine.

### 5.4 Performance

On a real host each parent read is a WMI call, so the number of reads sets the time of the disk choice. `VmDiskCleanupPlan` stops a parent walk at a disk that it knows, so it reads each disk one time. A walk of the full chain of each disk reads the shared chain again for each clone.

Results of `DiskCleanupBenchmarks` in `bench/HyperVmware.Benchmarks` (BenchmarkDotNet short job, .NET 8, Linux x64, a fixed cost for each parent read, a source with 8 snapshot disks and N linked clones of it):

| Linked clones | Full chain for each disk | `VmDiskCleanupPlan` | Ratio |
|---|---|---|---|
| 10 | 622 µs | 120 µs | 0.19 |
| 100 | 6.2 ms | 0.69 ms | 0.11 |
| 1000 | 62 ms | 6.3 ms | 0.10 |

To run the benchmark:

```
dotnet run -c Release --project bench/HyperVmware.Benchmarks -- --filter "*DiskCleanup*" --job short
```
