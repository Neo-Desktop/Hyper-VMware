# Virtual Machine Settings

This document is written in ASD-STE100 Simplified Technical English.

The "Virtual Machine Settings" dialog shows and changes the hardware and the options of one virtual machine. It has a look like the VMware Workstation settings dialog. For a summary, see the [user guide](USER-GUIDE.md#414-change-the-settings-of-a-virtual-machine). For the design, see [ARCHITECTURE.md](ARCHITECTURE.md#11-virtual-machine-settings).

## 1. Open the dialog

1. Select a virtual machine in the library or in the Home list, or open its tab.
2. Click VM > Settings, push Ctrl+D, or click "Edit virtual machine settings" on the tab of the virtual machine.

## 2. Parts of the dialog

| Part | Function |
|---|---|
| Hardware tab | Shows the devices: memory, processors, hard disks, CD/DVD drives, network adapters, SCSI controllers and serial ports. |
| Options tab | Shows the options: general, start/stop, snapshots, integration services, firmware and access control. |
| Add... | Adds a hard disk (new or existing file), a CD/DVD drive, a network adapter or a SCSI controller. |
| Remove | Removes the selected device. |
| Right pane | Shows the settings of the selected item. A red text shows a value that is not correct. |
| OK | Applies the changes and closes the dialog. |
| Apply | Applies the changes. The dialog stays open. |
| Cancel | Closes the dialog. The changes that you did not apply are lost. |

## 3. Hardware

| Item | Settings | Can change while the virtual machine runs |
|---|---|---|
| Memory | Startup memory, dynamic memory (minimum, maximum, buffer) and memory weight. Sizes are multiples of 2 MB. | Static memory size, and the dynamic memory values except "Enable dynamic memory". |
| Processors | Number of processors (up to 64 for generation 1, 240 for generation 2), hardware threads per core, reserve, limit, relative weight, nested virtualization, processor compatibility and host resource protection. | Reserve, limit and weight. |
| Hard Disk | File path (VHDX or VHD), new disk size and type (dynamic or fixed), expansion to a larger size, and device node for a new disk. | File and expansion for a SCSI disk. |
| CD/DVD | Empty, or an ISO file. Device node for a new drive. | The ISO file. |
| Network Adapter | Name, virtual switch, VLAN identifier, minimum and maximum bandwidth, dynamic or static MAC address, MAC address spoofing, DHCP guard, router advertisement guard, NIC teaming, VMQ, SR-IOV and port mirroring. | All values except the MAC address. |
| SCSI Controller | No values. You can add up to 4 controllers. You can remove a controller that has no drives. | No. |
| Serial Port | Named pipe path, for example `\\.\pipe\com1`. | Yes. |

### 3.1 Add a hard disk

1. Click Add... > Hard Disk (new virtual disk), or Add... > Hard Disk (existing virtual disk).
2. For a new disk, make sure that the path and the size are correct. The default folder is the default virtual hard disk folder of the host.
3. For an existing disk, type the path or click Browse.
4. If necessary, select a different device node.
5. Click OK or Apply.

When all the locations of the SCSI controllers are used, the dialog adds a new SCSI controller for the disk.

### 3.2 Expand a hard disk

1. Select the hard disk.
2. Type the new size in "New maximum size".
3. Click OK or Apply.
4. In the guest operating system, extend the partition.

You cannot make a disk smaller in this dialog.

## 4. Options

| Item | Settings | Can change while the virtual machine runs |
|---|---|---|
| General | Name, notes and smart paging file location. It also shows the firmware type, the configuration version, the configuration folder and the ID. | Name and notes. |
| Start/Stop | Action when the host starts, start delay, and action when the host shuts down. | Yes. |
| Snapshots | Snapshot (checkpoint) type, automatic snapshots and the snapshot folder. | Type and automatic snapshots. |
| Integration Services | Operating system shutdown, time synchronization, data exchange, heartbeat, backup and guest services. | Yes. |
| Firmware | Boot order. Secure boot and its template (generation 2). Num Lock (generation 1). | No. |
| Access Control | Encryption (TPM and encryption of the saved state and the migration traffic), key protector and restrictions (shielding). Generation 2 only. See [VM-ENCRYPTION.md](VM-ENCRYPTION.md). | No. |

## 5. How the changes are applied

1. The dialog validates all the pages. If a page has an error, the dialog shows the page and does not apply.
2. The dialog compares the edited settings with the settings that it read. It sends only the changes.
3. The changes are applied in this order: removed devices, options, processor and memory, key protector, security, integration services, serial ports, new controllers, new drives, changed drives, new network adapters, changed network adapters.
4. If a step fails, the steps after it are not applied. The steps before it stay applied. The dialog reads the settings again and shows the error.

## 6. Troubleshooting

| Message | Cause | Remedy |
|---|---|---|
| "... is not in the correct state for this change (power it off first)" | The change needs a virtual machine that is off. | Shut down the virtual machine and try again. |
| "The TPM and shielding need a key protector ..." | Hyper-V cannot turn on the TPM or shielding without a key protector. | On the Access Control page, click Add Key Protector. Then try again. For other messages, see [VM-ENCRYPTION.md](VM-ENCRYPTION.md#6-troubleshooting). |
| "The virtual switch ... does not exist." | The switch was removed after the dialog opened. | Click Cancel and open the dialog again. |
| "... the file was not found" | The VHDX, VHD or ISO path is not correct on the host. | Make sure that the path is a path on the Hyper-V host, not on your computer. |

## 7. Limits

- The Browse buttons work only when the host is this computer. For a remote host, type the path.
- The dialog does not show floppy drives, Fibre Channel adapters, GPU partitions or pass-through physical disks.
- You cannot move a drive that exists to a different controller.
- In demo mode (`--demo`), the changes stay in memory while the application runs. The Home list does not show them.
