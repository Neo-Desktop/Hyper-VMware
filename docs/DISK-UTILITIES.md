# Virtual disk utilities

The Virtual Disk Utilities dialog does the disk operations of the VMware Workstation hard disk settings on Hyper-V disks:

- **Map**: mount a disk on the host, so that you can open its files in File Explorer.
- **Compact**: make the disk file smaller. The host gets the unused space back.
- **Convert**: copy the disk to a new file with a different format (VHD or VHDX) or type (dynamically expanding or fixed size).

To expand a disk, use VM > Settings > Hard Disk > Expand.

## Open the dialog

1. Power off the virtual machine. Shut down the guest: a suspended virtual machine also uses its disks.
2. Select the virtual machine, or open its tab.
3. Click VM > Manage > Virtual Disk Utilities.

The dialog shows the hard disks of the virtual machine. For each disk, it shows the file, the format, the type, the maximum size, the file size, the parent disk and the mount state. Click Refresh to read the disks again.

## Map a disk on the host

1. Select the disk.
2. Keep "Open in read-only mode" selected, unless you must change files in the disk.
3. Click Map.

The status line shows the drive letters of the volumes. On a remote host, the volumes get drive letters on the host, and the dialog does not show them.

To remove the disk from the host, click Disconnect. Disconnect the disk before you power on the virtual machine. Hyper-V cannot start a virtual machine whose disk is mounted on the host.

CAUTION: A disk that you map with read/write access can change. Do not map a parent disk of a snapshot or a linked clone with read/write access. A change to a parent disk breaks its child disks.

## Compact a disk

1. Select the disk.
2. Click Compact.

The status line shows how much smaller the file is. To stop the operation, click Stop.

Hyper-V can compact these disks:

| Format | Dynamically expanding | Fixed size | Differencing |
|---|---|---|---|
| VHD | Yes | No | Yes |
| VHDX | Yes | Yes (the host gets the unused blocks back) | Yes |

A disk that is mounted on the host cannot be compacted. To get the best result, delete the files in the guest and empty its recycle bin first. A Windows guest can also run "Optimize Drives" before you compact the disk.

## Convert a disk

1. Select the disk.
2. Select the format and the type of the new file. The dialog proposes a conversion first: a VHD disk becomes a VHDX disk, and a VHDX disk changes its type.
3. Examine the path of the new file. It must not exist, and it must have the extension of the format.
4. To let the virtual machine use the new file, select "Use the new file in the virtual machine".
5. Click Convert.

The source file does not change, and the dialog does not delete it. When the virtual machine uses the new file and runs correctly, you can delete the old file.

Rules:

- A VHD file has a maximum size of 2040 GB. A larger disk can only be a VHDX file.
- A differencing disk (a snapshot disk or a linked clone disk) becomes a dynamically expanding or fixed size disk. The new file has the data of all the parent disks.
- The virtual machine cannot use the new file in place of a differencing disk, because its snapshots use the differencing disk. Delete the snapshots first, or keep the new file as a copy.
- A shared disk (VHD Set) cannot be converted, compacted or mounted.
- A fixed size disk needs free space on the host for its full maximum size.

## Demo mode

With `--demo`, the dialog uses sample disk data. The operations change only the sample data.
