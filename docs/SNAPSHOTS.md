# Snapshots

This document gives the procedures for snapshots, AutoProtect and the snapshot actions at power off. Hyper-V calls a snapshot a "checkpoint". This application uses the VMware word "snapshot". For the design, see [SNAPSHOTS-DETAILS.md](SNAPSHOTS-DETAILS.md).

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
| AutoProtect snapshot | Clock, blue | One snapshot that AutoProtect took. See 2.10. |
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

### 2.8.1 See the settings of a snapshot

1. Select the snapshot.
2. Click Settings. You can also right-click the snapshot and click Settings.

The Virtual Machine Settings dialog opens with the hardware and the options that the snapshot keeps. The dialog is read-only. To use these settings, go to the snapshot.

### 2.9 Snapshots of a template

When template mode is on, Delete and Delete with Children are not available, and the Snapshot Manager tells why. Linked clones can use the snapshot disks. See [TEMPLATES.md](TEMPLATES.md).

### 2.10 Use AutoProtect

AutoProtect takes a snapshot at an interval while the virtual machine is on. When there are more AutoProtect snapshots than the maximum, AutoProtect deletes the oldest AutoProtect snapshot. AutoProtect does not delete the snapshots that you take.

To start AutoProtect:

1. Open the settings of the virtual machine (VM > Settings or Ctrl+D).
2. On the Options tab, click AutoProtect.
3. Select "Enable AutoProtect".
4. Select the interval: half-hourly, hourly or daily.
5. Type the maximum number of AutoProtect snapshots, from 1 to 49. The default is 3.
6. Click OK.

AutoProtect takes the first snapshot in one minute or less. The name of an AutoProtect snapshot is "AutoProtect" and the date and time, for example "AutoProtect 2026-12-19 14:30". The first line of its description is "[AutoProtect]".

To keep an AutoProtect snapshot, remove the first line "[AutoProtect]" from its description in the Snapshot Manager (2.6), then click Save. The snapshot becomes a usual snapshot, and AutoProtect does not delete it.

To stop AutoProtect, clear "Enable AutoProtect". The AutoProtect snapshots stay.

AutoProtect operates only in these conditions:

- The virtual machine is on.
- Hyper-VMware runs on this computer, also in the notification area.
- The snapshot type on the Snapshots page is not "Disabled".
- Template mode is off. Linked clones can use the snapshots of a template, so AutoProtect does not take or delete snapshots of a template (2.9).

If an AutoProtect operation fails, the status bar shows the error. AutoProtect tries again after 10 minutes.

### 2.11 Revert or take a snapshot at power off

CAUTION: "REVERT TO SNAPSHOT" DISCARDS ALL THE CHANGES AFTER THE LAST SNAPSHOT, EACH TIME THE VIRTUAL MACHINE POWERS OFF.

1. Open the settings of the virtual machine (VM > Settings or Ctrl+D).
2. On the Options tab, click Snapshots.
3. In "When powering off", select one of these actions:

| Action | Result |
|---|---|
| Just power off | The virtual machine keeps its state. This is the default. |
| Revert to snapshot | The virtual machine goes back to its last snapshot. |
| Take a new snapshot | Hyper-VMware takes a snapshot of the virtual machine after it is off. The name is "Power off" and the date and time. |
| Ask me | A window asks you each time. The default button keeps the state. |

4. Click OK.

These events are a power off:

- Power Off or Shut Down in Hyper-VMware, in `hvrun` or in a different program.
- A shut down that starts in the guest operating system.
- A stop because of an error or because the host stops.

A restart of the guest, a suspend and a pause are not a power off. Go To, Revert and Branch in Hyper-VMware are also not a power off.

The action starts some seconds after the power off. Until it is complete, you cannot start the virtual machine in Hyper-VMware. If a different program starts the virtual machine first, Hyper-VMware does not revert it and shows a message in the status bar.

**When Hyper-VMware does not see the power off.** This occurs when Hyper-VMware is closed, the computer sleeps or the host is not connected. When Hyper-VMware sees the virtual machine again and it is off:

- "Revert to snapshot" does not start automatically. A window asks you first, because the virtual machine can have data that you want to keep.
- "Take a new snapshot" takes the snapshot, because a snapshot discards nothing.

If the virtual machine is on again at that time, nothing occurs until its next power off. To prevent missed events, let Hyper-VMware run in the notification area. See [PREFERENCES.md](PREFERENCES.md).

**Which snapshot the revert uses.** The revert goes to the nearest snapshot above "You Are Here" that you made. It does not use AutoProtect snapshots or automatic snapshots (one at each start). If the virtual machine has no such snapshot, the status bar shows an error and the virtual machine keeps its state.

When Hyper-V Replica is on, the revert always asks first, because the power off can be a part of a planned failover. When template mode is on, no action occurs.

## 3. Limits

- Hyper-V does not have AutoProtect. Hyper-VMware keeps the AutoProtect settings on this computer, and takes the snapshots only while it runs. A different computer or Hyper-V Manager does not take AutoProtect snapshots.
- When the virtual machine has 50 snapshots (the Hyper-V maximum) and no AutoProtect snapshot to delete, AutoProtect does not take a snapshot. Delete a snapshot to start AutoProtect again.
- Hyper-V does not have an action at power off. Hyper-VMware keeps the setting on this computer, and does the action only while it runs. If more than one computer has the setting for the same virtual machine, each computer does the action.
- "Take a new snapshot" does not delete old snapshots. At 50 snapshots (the Hyper-V maximum), the status bar shows an error. Delete a snapshot.
- If you go to a snapshot in Hyper-V Manager while the virtual machine is on, Hyper-VMware sees a power off and does the action.
- Hyper-V automatic checkpoints (one checkpoint at each start) are different from AutoProtect. They show in the tree as usual snapshots.
- The tree does not show recovery checkpoints that backup software makes. The children of a recovery checkpoint show below its nearest shown ancestor.
