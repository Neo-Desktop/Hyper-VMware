# Export and Import

This document gives the procedures to export and import virtual machines, and the design of the function.

To import a VMware virtual machine or an OVF package, see [VMWARE-IMPORT.md](VMWARE-IMPORT.md). To export a virtual machine for VMware, see [OVF-EXPORT.md](OVF-EXPORT.md).

## 1. Paths are on the host

All paths in the Export and Import dialogs are paths on the Hyper-V host. They are not paths on the computer that shows the UI.

- When the host is this computer, you can use the Browse buttons.
- When the host is a remote computer, the Browse buttons are not available. Type the path on the host, for example `D:\Exports`. A network path (`\\server\share\...`) is also possible. The computer account of the host must have write access to the share.

## 2. Export a virtual machine

1. Select the virtual machine in the library or in the Home list. You can also open its tab.
2. Click File > Export Virtual Machine.
3. Type the export folder, or click Browse.
4. Select the options:

   | Option | Function |
   |---|---|
   | Put the export in a subfolder | Makes a subfolder with the name of the virtual machine. The dialog shows the result folder. |
   | Include snapshots | Exports all snapshots. Clear it to export only the current state. |
   | Capture state (only when the virtual machine is not off) | Saved state: memory and disks (recommended). Application consistent: the guest backup service (VSS) makes the data stable. Crash consistent: disks only. These options need Windows Server 2016, Windows 10 or later on the host. |

5. Click Export.

The dialog shows the progress. To stop the export, click Stop. When the export is complete, click Close.

The export folder has the subfolders `Virtual Machines`, `Virtual Hard Disks` and (with snapshots) `Snapshots`. This is the same structure as an export from Hyper-V Manager.

### 2.1 Export one snapshot

To export one snapshot as a new virtual machine, select the snapshot in the Snapshot Manager (Ctrl+M) and click Export. The dialog does not show "Include snapshots" or the capture state, because the export has only the snapshot. The exported virtual machine has the configuration and the disks of the snapshot, and no snapshots. Import it as usual.

## 3. Import a virtual machine

1. Click File > Import Virtual Machine. You can also click the "Import a Virtual Machine" tile on the Home tab.
2. In "Import from", type the export folder. You can also type the `Virtual Machines` folder, or the configuration file (`.vmcx`) in it. For a network path, type the configuration file.
3. Select the import type:

   | Import type | Unique ID | Files |
   |---|---|---|
   | Copy (default) | New | The import copies the files to the destination folder. Use this type to make a second virtual machine from one export. |
   | Restore | Same | The import copies the files to the destination folder. A virtual machine with the same ID must not be on the host. |
   | Register in place | Same | The virtual machine uses the files in the export folder. Do not delete or move the export after the import. |

4. For Copy and Restore, type the destination folder. The application makes the folder if it is not there.
5. Optional: type a new name.
6. Click Import.
7. If the host does not have a virtual switch of the virtual machine, the import stops before it copies files, and the dialog shows the "Networks" part. For each missing switch, select a switch of the host or "Not connected". Then click Import again.

When the import is complete, the list refreshes and shows the virtual machine.

### 3.1 Limits of the import

- Copy and Restore put the disks in `<destination>\Virtual Hard Disks`.
  - Without snapshots, each disk becomes a new single disk. A differencing disk becomes a dynamic disk with all the data of its parents.
  - With snapshots, the import copies all the disk files without a change, also the parent disks. Thus, all the snapshots stay.
- On a remote host, the copy of a disk file with snapshots shows no progress for the file, and Stop works only between two files.
- ISO files of DVD drives are not copied. The virtual machine uses the same ISO path.
- When the host has a switch with the same name and a different ID, the import uses it and does not ask. The snapshots get the same switches as the current state.

## 4. Troubleshooting

| Message | Cause | Remedy |
|---|---|---|
| "The ... must be a full path on the host" | The path does not start with a drive letter or `\\`. | Type a full path, for example `D:\Exports`. |
| "No virtual machine configuration file is in ..." | The folder is not an export folder. | Select the export folder. It has a `Virtual Machines` subfolder. |
| "The folder ... has more than one virtual machine" | The `Virtual Machines` folder has more than one `.vmcx` file. | Select the configuration file to import. |
| "The folder ... cannot be made" | The application cannot make the destination folder on a remote host. | Make the folder on the host, then try again. |
| "Checking the virtual machine failed: ..." | Hyper-V found a problem, for example a missing disk, or a virtual machine with the same ID. | Read the Hyper-V message. Correct the cause, or use the Copy import type. |
| "The host does not have all the virtual switches ..." | The export uses a switch that is not on the host. | Select a switch for each one in "Networks", then click Import again. |
| "The file ... exists. Select a different destination folder." | The destination has a disk file with the same name. | Select an empty folder. |
| "Reading the disk ... failed: ..." | A disk or a parent disk of a snapshot is not where the export says. | Put the export folder back to its first location, or export the virtual machine again. |

When an import fails, the application removes the planned virtual machine and the disk copies that it made.

## 5. Design

### 5.1 Classes

| Class | Function |
|---|---|
| `IVmTransferService` | The interface: `ExportAsync` and `ImportAsync`. |
| `VmTransferServiceBase` | Checks the settings. Its base class `HostOperationServiceBase` sends the first and last progress values, and changes unexpected errors to `HyperVServiceException`. A subclass does only the hypervisor work. |
| `WmiVmTransferService` | The WMI implementation (see 5.2). |
| `DemoVmTransferService` | Sample progress for `--demo`. It does not change files. |
| `Services/Wmi/WmiHostSession` | The WMI connections, queries and file operations on the host. The clone service also uses it. |
| `Services/Wmi/WmiPlannedImport` | Makes the virtual machine through a planned system (section 5.2). `FullCopyDiskProvisioner` copies the disks of a virtual machine without snapshots. |
| `Manage/DiskChainCopyPlan` | The pure copy plan for a virtual machine with snapshots: each file of each disk chain one time, the parents first, with the new parent of each copy. |
| `Manage/SwitchConnectionPlan` | The pure network plan: which connections change, and which switches the user must select. |
| `MissingSwitchException` | Gives the missing switches and the switches of the host to the Import dialog. |
| `Services/Wmi/NativeFileCopy` | Copies a disk file with `CopyFileEx`, so that the copy has progress and can stop. |
| `Services/Wmi/WmiConnector` | Makes WMI connections with the same options and messages as `WmiHyperVService`. |
| `Services/Wmi/WmiMethodRunner` | Calls a Hyper-V method, waits for its `Msvm_ConcreteJob`, sends the progress and stops the job on cancel. |
| `Services/Wmi/WmiText` | WQL quotes and CIM-XML reads. It does not use WMI, so the unit tests can test it. |
| `OperationDialogViewModelBase`, `TransferDialogViewModelBase` | Run the operation, show the progress and errors, and let the user stop it. `ExportDialogViewModel` and `ImportDialogViewModel` give the settings. |
| `TransferDialogWindow`, `TransferFooter`, `OperationStatusPanel` | The common window behavior and the common bottom part of the dialogs. |

`App.CreateTransferService` selects the demo or the WMI service. `MainWindow.Transfer.cs` opens the dialogs.

### 5.2 WMI calls

All methods are on `Msvm_VirtualSystemManagementService` unless the table gives a different class.

| Step | WMI call |
|---|---|
| Export | `ExportSystemDefinition` with a `Msvm_VirtualSystemExportSettingData` (from the association `Msvm_SystemExportSettingData`). The service sets `CopySnapshotConfiguration`, `CopyVmStorage`, `CopyVmRuntimeInformation`, `CreateVmExportSubdirectory` and, when the host has it, `CaptureLiveState`. |
| Export one snapshot | The same call with `CopySnapshotConfiguration` 2 (`SnapshotExportMode.OneSnapshot`) and `SnapshotVirtualSystem` = the path of the snapshot `Msvm_VirtualSystemSettingData`. `WmiHostSession.GetSnapshot` finds the snapshot. The clone service uses the same method. |
| Find the configuration file | `CIM_DataFile` query in `root\cimv2` for `.vmcx` (then `.xml`) files in `Virtual Machines`. |
| Read the configuration | `ImportSystemDefinition` makes a `Msvm_PlannedComputerSystem`. |
| Find the snapshots | The association `Msvm_SnapshotOfVirtualSystem` of the planned system. |
| Connect the networks | `ModifyResourceSettings` for each `Msvm_EthernetPortAllocationSettingData` of the current state and of the snapshots: a new `HostResource`, or `EnabledState` 3 (not connected). This is before the disk copy. |
| Change the folders (Copy, Restore) | `ModifySystemSettings`: `ConfigurationDataRoot`, `SnapshotDataRoot`, `SwapFileDataRoot`. |
| Copy the disks with snapshots (Copy, Restore) | A file copy on the host (`CopyFileEx`, or `CIM_DataFile.Copy` for a remote host), `Msvm_ImageManagementService.SetParentVirtualHardDisk` for each child disk, then `ModifyResourceSettings` for the disks of the current state and of each snapshot. |
| Copy the disks without snapshots (Copy, Restore) | `Msvm_ImageManagementService.ConvertVirtualHardDisk` for each `Msvm_StorageAllocationSettingData` with `ResourceType` 31, then `ModifyResourceSettings` with the new `HostResource`. |
| Check | `ValidatePlannedSystem`. |
| Register | `RealizePlannedSystem`. |
| Clean up after an error | `DestroySystem` for the planned system, and `CIM_DataFile.Delete` for the disk copies. |

The host does all file work. Thus, the function works for a remote host and does not send disk data through the network to the UI computer. The one exception is a virtual machine with snapshots when a path is a network path: then the UI computer copies the files.

### 5.3 Tests

`tests/HyperVmware.Tests` has unit tests for the settings checks, the path helpers, `WmiText`, the demo service and the dialog view models. `tests/HyperVmware.Manage.Tests` has the tests for the disk and network plans. The WMI calls need a Hyper-V host. Do the manual test in section 6 on a host.

## 6. Manual test on a Hyper-V host

1. Export a virtual machine that is off, with snapshots. Make sure that the folder has `Virtual Machines`, `Virtual Hard Disks` and `Snapshots`.
2. Export a running virtual machine with "Saved state". Make sure that the virtual machine continues to run.
3. Import the first export with Copy and a new name. Make sure that the new virtual machine starts, and that its disks are in the destination folder. Apply each snapshot, and make sure that it starts.
4. Import an export with snapshots with Restore after you delete the original virtual machine.
5. Import an export with "Register in place".
6. Import an export with Copy when its virtual switch is missing. Make sure that "Networks" shows and that no planned virtual machine stays (`Get-VM` does not show it). Select a switch, and import again. Make sure that the adapter uses the switch, also after you apply a snapshot.
7. Do steps 1 and 3 on a remote host.
8. In the Snapshot Manager, export a snapshot that is not the current snapshot. Make sure that the export has no `Snapshots` subfolder. Import it with Copy, and make sure that the new virtual machine has the disk contents of the snapshot.
