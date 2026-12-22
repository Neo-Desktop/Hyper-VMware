# Clone a Virtual Machine

This document gives the procedure to clone a virtual machine, the two clone types, and the design of the function.

## 1. Clone types

| Clone type | Disks of the clone | Speed and size | Dependency |
|---|---|---|---|
| Linked clone | A differencing disk for each disk. The parent of each differencing disk is a snapshot disk of the source. | Ready in seconds. Uses disk space only for the changes. | The clone needs the source disks and the snapshot. |
| Full clone | A new single disk for each disk, with all the data. | The time and the space are the same as a copy of the disks. | The clone does not need the source. |

Both clone types give the clone a new unique ID. Each network adapter with a static MAC address gets a dynamic MAC address. The clone starts from off: the clone does not get the saved memory of the source or of a snapshot.

All paths are paths on the Hyper-V host. For a remote host, Browse shows the folders of the host. See [REMOTE-HOSTS.md](REMOTE-HOSTS.md#32-browse-the-files-of-a-remote-host).

## 2. Clone a virtual machine

1. Select the virtual machine in the library or in the Home list, or open its tab.
2. Click VM > Manage > Clone. You can also click "Clone this virtual machine..." on the tab of the virtual machine. To clone one snapshot, select it in the Snapshot Manager (Ctrl+M) and click Clone: the wizard opens with the snapshot selected.
3. On the "Clone Source" page, select the state to clone:

   | Clone source | Result |
   |---|---|
   | The current state in the virtual machine | For a linked clone, the wizard makes a new snapshot "Linked clone: <name>" and keeps it. For a full clone of a virtual machine that is not off, the wizard makes a temporary snapshot and removes it after the copy. For a full clone of a virtual machine that is off, the wizard copies the current disks. |
   | An existing snapshot | The wizard uses the snapshot that you select. The list shows the snapshot tree. The newest snapshot is selected first. |

4. Click Next.
5. On the "Clone Type" page, select "Create a linked clone" or "Create a full clone". Click Next.
6. On the last page, type the name of the clone. The default is "Clone of <source name>".
7. Make sure that the location is correct. The location follows the name until you change it.
8. Read the summary. It tells what the clone does with the source.
9. Click Finish.

The wizard shows the progress. To stop the clone, click Stop. When the clone is complete, the list refreshes and shows the new virtual machine. Click Close.

## 3. Rules for linked clones

> **CAUTION:** A linked clone does not start when its parent disks change or are not there.

- Turn on template mode for the source. Then Hyper-VMware does not delete the source, its snapshots or its disks. See [TEMPLATES.md](TEMPLATES.md).
- Do not delete the snapshot that the linked clone uses. When Hyper-V deletes a snapshot, it merges the snapshot disk with its child disk. This changes the parent disk of the clone.
- Do not move, delete or edit the disks of the source.
- You can start, change and delete the source virtual machine. You can also make more snapshots of the source.
- You can make more linked clones from the same snapshot.
- To make a linked clone independent, use Hyper-V Manager > Edit Disk > Merge on the disk of the clone, or make a full clone of the linked clone.

## 4. Limits

- A linked clone cannot use a shared disk (`.vhds`). Make a full clone.
- The clone does not copy pass-through physical disks. The clone refers to the same physical disk.
- ISO files of DVD drives are not copied. The clone uses the same ISO path.
- A clone of the current state needs a snapshot when it is a linked clone or when the source is not off. If checkpoints are off for the source, turn on checkpoints, or turn off the source and make a full clone.
- A production checkpoint needs the guest backup service. If Hyper-V cannot make a production checkpoint and "Create standard checkpoints if it's not possible to create a production checkpoint" is cleared in the source settings, the clone stops with the Hyper-V error.

## 5. Troubleshooting

| Message | Cause | Remedy |
|---|---|---|
| "Type a name for the clone." or "The name of the clone must not have these characters..." | The name is empty, or it has a character that a folder name cannot have. | Type a different name. |
| "The location of the clone must be a full path on the host" | The location does not start with a drive letter or `\\`. | Type a full path, for example `D:\Hyper-V\Web02`. |
| "Making a snapshot of the source failed: ..." | Hyper-V cannot make the snapshot. For example, checkpoints are off. | See section 4. |
| "A linked clone cannot use the shared disk ..." | The source has a shared disk. | Make a full clone. |
| "Checking the virtual machine failed: ..." | Hyper-V found a problem. For example, a virtual switch of the source is not on the host. | Read the Hyper-V message and correct the cause. |
| "The clone is complete, but the temporary snapshot ... cannot be removed." | Hyper-V did not remove the temporary snapshot of a full clone. | Delete the snapshot in Hyper-V Manager. |

When a clone fails or stops, the application removes the planned virtual machine, the new disks, the temporary export folder and the snapshot that the clone made.

## 6. Design

### 6.1 Classes

| Class | Function |
|---|---|
| `IVmCloneService` | The interface: `GetSnapshotsAsync` and `CloneAsync`. |
| `VmCloneServiceBase` | Checks the settings, selects the source plan (`CloneSourcePlan`), gives the snapshot names and sorts the snapshot tree. A subclass does only the hypervisor work. |
| `HostOperationServiceBase` | The common base of the clone and transfer services: path checks, the first and last progress values, and the change of unexpected errors to `HyperVServiceException`. |
| `WmiVmCloneService` | The WMI implementation (see 6.2). |
| `DemoVmCloneService` | Sample snapshots and sample progress for `--demo`. It does not change files. |
| `Services/Wmi/WmiHostSession` | The WMI connections to the host, and the common queries and file operations. The clone, export and import services use it. |
| `Services/Wmi/WmiPlannedImport` | Makes a virtual machine from a configuration file through a planned system. The import uses it directly. |
| `Services/Wmi/WmiPlannedClone` | A subclass of `WmiPlannedImport`. It names the disks after the clone and gives new MAC addresses. |
| `Services/Wmi/WmiDiskProvisioner` | Makes each new disk. `FullCopyDiskProvisioner` copies the disk. `DifferencingDiskProvisioner` makes a differencing disk. |
| `ScaledProgress` | Puts the progress of one part of the operation in its range of the full operation. |
| `WizardViewModelBase` | A multi-page wizard with Back, Next and Finish. It is a subclass of `OperationDialogViewModelBase`. |
| `CloneWizardViewModel`, `CloneWizard` | The Clone Virtual Machine Wizard. |
| `OperationStatusPanel` | The progress, step text and error. The Export, Import and Clone windows use it. |

`App.CreateCloneService` selects the demo or the WMI service. `MainWindow.Clone.cs` opens the wizard.

### 6.2 WMI calls

| Step | Percent | WMI call |
|---|---|---|
| Make a snapshot (only for a new or temporary snapshot) | 0-8 | `Msvm_VirtualSystemSnapshotService.CreateSnapshot` with `SnapshotType` 2. Then `ModifySystemSettings` gives the snapshot its name. |
| Export the configuration | 8-12 | `ExportSystemDefinition` to `<location>\.clone-<GUID>` with `CopyVmStorage` and `CopyVmRuntimeInformation` off. For a snapshot, `CopySnapshotConfiguration` is 2 (one snapshot) and `SnapshotVirtualSystem` is the snapshot. The export refers to the source disks. It does not copy them. |
| Read the configuration | 12-16 | `ImportSystemDefinition` with `GenerateNewSystemIdentifier` on makes a `Msvm_PlannedComputerSystem`. |
| Change the folders and the name | 16-17 | `ModifySystemSettings`: `ElementName`, `ConfigurationDataRoot`, `SnapshotDataRoot`, `SwapFileDataRoot`. |
| Make the disks | 17-85 | Full clone: `Msvm_ImageManagementService.ConvertVirtualHardDisk`. Linked clone: `CreateVirtualHardDisk` with `Type` 4 (differencing), `ParentPath` = the source disk and the `Format` of the parent. Then `ModifyResourceSettings` with the new `HostResource`. |
| New MAC addresses | 85 | `ModifyResourceSettings` with `StaticMacAddress` off for each `Msvm_SyntheticEthernetPortSettingData` and `Msvm_EmulatedEthernetPortSettingData` that has a static address. |
| Check and register | 86-94 | `ValidatePlannedSystem`, then `RealizePlannedSystem`. |
| Remove the temporary snapshot (full clone of a running source) | 95-99 | `Msvm_VirtualSystemSnapshotService.DestroySnapshot`. |
| Remove the temporary export | - | `CIM_DataFile.Delete` and `Win32_Directory.Delete` in `root\cimv2`. |

Why a snapshot: the parent of a differencing disk must not change. A Hyper-V snapshot freezes its disk, because the virtual machine writes to a new child disk after the snapshot. A full clone of a running virtual machine also uses a snapshot, because the current disks are in use.

The snapshot list comes from `Msvm_VirtualSystemSettingData` with `VirtualSystemType = 'Microsoft:Hyper-V:Snapshot:Realized'` and the source GUID in `VirtualSystemIdentifier`. The `Parent` reference gives the tree.

### 6.3 Tests

`tests/HyperVmware.Tests` has unit tests for the settings checks, the source plan, the snapshot tree order, `ScaledProgress`, `WmiText.ReadPathKey`, the demo service and the wizard view model. The WMI calls need a Hyper-V host. Do the manual test in section 7 on a host.

## 7. Manual test on a Hyper-V host

1. Make a linked clone of the current state of a running virtual machine. Make sure that the source has a new snapshot "Linked clone: <name>". Make sure that `Get-VHD` on the clone disk shows `VhdType` Differencing and the snapshot disk as `ParentPath`.
2. Start the clone and the source at the same time. Make sure that they have different MAC addresses.
3. Make a linked clone from an existing older snapshot. Make sure that the clone shows the state of that snapshot.
4. Make a full clone of a virtual machine that is off. Make sure that no snapshot is made and that the clone disk is not a differencing disk.
5. Make a full clone of a running virtual machine. Make sure that the temporary snapshot is removed after the clone.
6. Stop a full clone during the disk copy. Make sure that no planned virtual machine, no new disk, no `.clone-*` folder and no new snapshot stays.
7. Do steps 1 and 4 on a remote host.
