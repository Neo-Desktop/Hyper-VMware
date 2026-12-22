# Virtual disk utilities

The Virtual Disk Utilities dialog does the disk operations of the VMware Workstation hard disk settings and of the Hyper-V Manager disk wizards:

- **Examine**: see the format, type, sizes, layout and parent of a disk, and the virtual machines that use it.
- **New Disk**: make a disk that no virtual machine uses.
- **Map**: mount a disk on the host, so that you can open its files in File Explorer.
- **Compact**: make the disk file smaller. The host gets the unused space back.
- **Convert**: copy the disk to a new file with a different format (VHD or VHDX) or type (dynamically expanding or fixed size).
- **Change size**: expand or shrink a disk.
- **Merge**: write the changes of a differencing disk into its parent.
- **Connect parent**: connect a differencing disk to its parent after the parent moved.

## Open the dialog

For the disks of a virtual machine:

1. Power off the virtual machine. Shut down the guest: a suspended virtual machine also uses its disks.
2. Select the virtual machine, or open its tab.
3. Click VM > Manage > Virtual Disk Utilities.

The dialog shows the hard disks of the virtual machine. For each disk, it shows the file, the format, the type, the maximum size, the file size, the parent disk and the mount state. Click Refresh to read the disks again.

For the other disk files on a host, click Edit > Virtual Disk Utilities. You can also right-click the host in the library and click Virtual Disk Utilities. The list is empty at the start.

## Open a disk

1. In "Open a disk on the host", type the path, or click Browse. For a remote host, Browse shows the files of the host.
2. Click Open.

The disk goes into the list. "Used by" shows the virtual machines that use the disk, and the virtual machines that use a child of it, for example a snapshot or a linked clone. To examine the parent, click Open Parent.

You can examine a disk that a virtual machine uses. To change it, open the dialog from that virtual machine.

## Make a new disk

1. Click New Disk.
2. Select the type:

   | Type | Function |
   |---|---|
   | Dynamically expanding | The file grows when the guest writes data. |
   | Fixed size | The file has its full size immediately. |
   | Differencing | The file keeps only the changes to a parent disk. It has the size of the parent. |

3. Type the path of the new file. The extension selects the format: `.vhdx` or `.vhd`.
4. Type the maximum size, or the parent disk for a differencing disk. The parent must have the same format.
5. Click Create.

To use the disk, add it in VM > Settings.

CAUTION: Do not change the parent of a differencing disk. A change to a parent disk damages its child disks.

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

## Change the size of a disk

1. To shrink a disk, first make its last partition smaller in the guest. Then shut down the guest.
2. Select the disk, type the new maximum size and click Change.
3. After you expand a disk, expand the partition in the guest.

| Format | Expand | Shrink |
|---|---|---|
| VHDX | All types | All types, down to the end of the last partition |
| VHD | Dynamically expanding and fixed size | No. Convert the disk to VHDX first. |

A snapshot disk, a shared disk (VHD Set), and a disk that is the parent of a snapshot or a linked clone cannot change their size.

## Merge a disk into its parent

1. Select the differencing disk and click Merge into Parent.
2. Read the message, then click Yes.

The parent then has the data of the two disks, and it takes the place of the disk in the list. The file of the merged disk is not a valid disk after this. You can delete it.

The dialog refuses the merge when a virtual machine uses one of the two disks or a different child of the parent. For a snapshot, delete the snapshot in the Snapshot Manager. For a linked clone, use Convert: the new file has the data of all the parents, and the parent does not change.

CAUTION: The dialog cannot find the child disks that no virtual machine uses. A merge damages them.

## Connect a parent disk

When the parent of a differencing disk moves or gets a different name, the host cannot read the disk.

1. Select the disk. The dialog shows the problem.
2. In "Parent disk", type the new path of the parent.
3. Click Connect Parent.

Hyper-V refuses a parent with a different identifier. Select "Accept a parent with a different identifier" only when you are sure that the content of the parent is the same.

CAUTION: When the content of the parent is different, the data of the differencing disk is damaged. Make a copy of the two files first.

## Demo mode

With `--demo`, the dialog uses sample disk data. The operations change only the sample data.
