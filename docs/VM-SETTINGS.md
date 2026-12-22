# Virtual Machine Settings

The "Virtual Machine Settings" dialog shows and changes the hardware and the options of one virtual machine. It has a look like the VMware Workstation settings dialog. For a summary, see the [user guide](USER-GUIDE.md#414-change-the-settings-of-a-virtual-machine). For the design, see [ARCHITECTURE.md](ARCHITECTURE.md#11-virtual-machine-settings).

## 1. Open the dialog

1. Select a virtual machine in the library or in the Home list, or open its tab.
2. Click VM > Settings, push Ctrl+D, or click "Edit virtual machine settings" on the tab of the virtual machine.

## 2. Parts of the dialog

| Part | Function |
|---|---|
| Hardware tab | Shows the devices: memory, processors, hard disks, physical disks, the key storage drive (generation 1), CD/DVD drives, the floppy drive (generation 1), network adapters, SCSI controllers, serial ports, GPU partitions, PCI devices, the display and the battery. |
| Options tab | Shows the options: general, start/stop, snapshots, AutoProtect, integration services, firmware and access control. |
| Add... | Adds a hard disk (new or existing file), a CD/DVD drive, a physical (pass-through) disk, a network adapter, a legacy network adapter (generation 1), a SCSI controller, a key storage drive (generation 1), a GPU partition (GPU-P) or a PCI device (Discrete Device Assignment). |
| Remove | Removes the selected device. |
| Right pane | Shows the settings of the selected item. A red text shows a value that is not correct. |
| OK | Applies the changes and closes the dialog. |
| Apply | Applies the changes. The dialog stays open. |
| Cancel | Closes the dialog. The changes that you did not apply are lost. |

## 3. Hardware

| Item | Settings | Can change while the virtual machine runs |
|---|---|---|
| Memory | Startup memory, dynamic memory (minimum, maximum, buffer), memory weight and the maximum memory in a virtual NUMA node. Sizes are multiples of 2 MB. | Static memory size, and the dynamic memory values except "Enable dynamic memory". |
| Processors | Number of processors (up to 64 for generation 1; for generation 2, [the limit of the host](VM-SETTINGS-ADVANCED.md#21-processor-and-memory-limits)), hardware threads per core, reserve, limit, relative weight, nested virtualization, processor compatibility for migration, processor compatibility for older operating systems (`LimitCPUID`, for Windows NT 4.0, 9x and MS-DOS), host resource protection, and the virtual NUMA topology (processors in a node, nodes in a socket). | Reserve, limit and weight. |
| Hard Disk | File path (VHDX, VHD or VHD Set), new disk size and type (dynamic or fixed), expansion to a larger size, device node, Quality of Service (minimum and maximum IOPS) and disk sharing. | File, expansion and IOPS for a SCSI disk. |
| Physical Hard Disk | An offline disk of the host. Device node. | Add and remove on a SCSI controller. |
| Key Storage Drive | Generation 1 only. No values. The guest keeps its BitLocker keys on it. | No. |
| CD/DVD | Empty, or an ISO file. Device node. | The ISO file. |
| Floppy | Generation 1 only. Empty, or a floppy disk image (.vfd, .img, .ima, .flp, .dsk, .imd, .imz or .gz file). "Create a new blank floppy image" makes a new 1.44 MB .vfd file. See [FLOPPY-IMAGES.md](FLOPPY-IMAGES.md). | Yes. |
| Network Adapter | Name, virtual switch, VLAN (access, trunk or private VLAN), minimum and maximum bandwidth, bandwidth weight, dynamic or static MAC address, MAC address spoofing, DHCP guard, router advertisement guard, NIC teaming, VMQ, SR-IOV, port mirroring, device naming and protected network. | All values except the MAC address. |
| SCSI Controller | No values. You can add up to 4 controllers. You can remove a controller that has no drives. | No. |
| Serial Port | Named pipe path, for example `\\.\pipe\com1`. | Yes. |
| GPU Partition | Host GPU (or any GPU), and the minimum, optimal and maximum VRAM, encode, decode and compute resources. See [GPU-AND-PCI-PASSTHROUGH.md](GPU-AND-PCI-PASSTHROUGH.md). | No. |
| PCI Device | A host PCI Express device that is dismounted from the host (Discrete Device Assignment). See [GPU-AND-PCI-PASSTHROUGH.md](GPU-AND-PCI-PASSTHROUGH.md). | No. |
| Fibre Channel Adapter | Virtual SAN, and the WWNN and WWPN of address set A and set B. Up to 4 adapters. See [VIRTUAL-SAN.md](VIRTUAL-SAN.md). | No. |
| Display | Screen resolution of the synthetic display: the default resolution, all resolutions up to a maximum, or one resolution. | No. |
| Battery | Pass-through of the host battery. The host must be Windows 10 version 1709 or later, or Windows Server 2016 or later. | No. |

For the procedures and the limits of the IOPS, VLAN, NUMA, display and battery settings, see [VM-SETTINGS-ADVANCED.md](VM-SETTINGS-ADVANCED.md). For legacy network adapters, the key storage drive, physical disks, shared disks and VHD Set files, see [VM-SETTINGS-DEVICES.md](VM-SETTINGS-DEVICES.md).

### 3.1 Add a hard disk

1. Click Add... > Hard Disk (new virtual disk), or Add... > Hard Disk (existing virtual disk).
2. For a new disk, make sure that the path and the size are correct. The default folder is the default virtual hard disk folder of the host.
3. For an existing disk, type the path or click Browse.
4. If necessary, select a different device node.
5. Click OK or Apply.

When all the locations of the SCSI controllers are used, the dialog adds a new SCSI controller for the disk.

### 3.1.1 Move a drive to a different controller

1. Shut down the virtual machine.
2. Select the hard disk, the physical disk or the CD/DVD drive.
3. In "Virtual device node", select a free location. To use a new controller, first click Add... > SCSI Controller.
4. Click OK or Apply.

Hyper-V cannot change the location of a drive. The application detaches the drive and attaches it again at the new location. The disk file does not change. If a step fails, the application puts the drive back. If that is not possible, the error message gives the path of the disk, so that you can add it again.

- A generation 1 virtual machine starts only from an IDE disk. Do not move its system disk to a SCSI controller.
- A disk with snapshots cannot move. Delete the snapshots first.
- In generation 2, the drive keeps its position in the boot order.

### 3.2 Expand a hard disk

1. Select the hard disk.
2. Type the new size in "New maximum size".
3. Click OK or Apply.
4. In the guest operating system, extend the partition.

You cannot make a disk smaller in this dialog.

### 3.3 Use a floppy disk

Each generation 1 virtual machine has one floppy drive. You cannot add or remove it. Generation 2 virtual machines have no floppy drive.

1. Select Floppy.
2. Click "Use floppy image file".
3. Type the path of the image file on the host, or click Browse.
4. To make a new disk, select "Create a new blank floppy image". The path must be a new .vfd file.
5. Click OK or Apply.

To eject the disk, click "Empty (no media)". You can do these steps while the virtual machine runs. A new disk has no file system: format it in the guest. To start the guest from the floppy disk, move Floppy to the top of the boot order on the Firmware page.

Hyper-V uses only .vfd files with a 720 KB or 1.44 MB disk. For another format or a smaller disk, the application writes a .vfd copy next to the image (for example, dos.img.vfd) and uses the copy. For the formats, the sizes and the limits, see [FLOPPY-IMAGES.md](FLOPPY-IMAGES.md).

### 3.4 Add a GPU partition or a PCI device

1. Shut down the virtual machine.
2. Click Add... > GPU Partition (GPU-P), or Add... > PCI Device (Discrete Device Assignment).
3. Select the GPU or the device.
4. Click OK or Apply.

The dialog also sets the stop action, the cache types and the memory-mapped I/O space that Hyper-V needs. For the procedures and the host preparation, see [GPU-AND-PCI-PASSTHROUGH.md](GPU-AND-PCI-PASSTHROUGH.md).

## 4. Options

| Item | Settings | Can change while the virtual machine runs |
|---|---|---|
| General | Name, notes and smart paging file location. It also shows the firmware type, the configuration version, the configuration folder and the ID. | Name and notes. |
| Start/Stop | Action when the host starts, start delay, and action when the host shuts down. | Yes. |
| Snapshots | Snapshot (checkpoint) type, automatic snapshots, the snapshot folder and the action at power off. This computer keeps the action, not the host. See [SNAPSHOTS.md](SNAPSHOTS.md#211-revert-or-take-a-snapshot-at-power-off). | Type, automatic snapshots and the action at power off. |
| AutoProtect | On or off, the interval (half-hourly, hourly or daily) and the maximum number of AutoProtect snapshots (1 to 49). This computer keeps these settings, not the host. See [SNAPSHOTS.md](SNAPSHOTS.md#210-use-autoprotect). | Yes. |
| Integration Services | Operating system shutdown, time synchronization, data exchange, heartbeat, backup and guest services. | Yes. |
| Firmware | Boot order. Secure boot and its template (generation 2). Num Lock (generation 1). | No. |
| Access Control | Encryption (TPM and encryption of the saved state and the migration traffic), key protector and restrictions (shielding). Generation 2 only. See [VM-ENCRYPTION.md](VM-ENCRYPTION.md). | No. |

## 5. How the changes are applied

1. The dialog validates all the pages. If a page has an error, the dialog shows the page and does not apply.
2. The dialog compares the edited settings with the settings that it read. It sends only the changes.
3. The changes are applied in this order: removed devices, new controllers, moved drives, options (with the memory-mapped I/O space), processor and memory, key protector, security, integration services, serial ports, new drives, changed drives, new network adapters, changed network adapters, GPU partitions and PCI devices, Fibre Channel adapters.
4. If a step fails, the steps after it are not applied. The steps before it stay applied. The dialog reads the settings again and shows the error.

## 6. Troubleshooting

| Message | Cause | Remedy |
|---|---|---|
| "... is not in the correct state for this change (power it off first)" | The change needs a virtual machine that is off. | Shut down the virtual machine and try again. |
| "The TPM and shielding need a key protector ..." | Hyper-V cannot turn on the TPM or shielding without a key protector. | On the Access Control page, click Add Key Protector. Then try again. For other messages, see [VM-ENCRYPTION.md](VM-ENCRYPTION.md#6-troubleshooting). |
| "The virtual switch ... does not exist." | The switch was removed after the dialog opened. | Click Cancel and open the dialog again. |
| "Assign the PCI device ... failed" | The device is not dismounted from the host, or a different virtual machine uses it. | See [GPU-AND-PCI-PASSTHROUGH.md](GPU-AND-PCI-PASSTHROUGH.md#5-troubleshooting). |
| "... the file was not found" | The VHDX, VHD, ISO or VFD path is not correct on the host. | Make sure that the path is a path on the Hyper-V host, not on your computer. |

## 7. Limits

- The dialog does not show Fibre Channel adapters, GPU partitions or pass-through physical disks.
- In demo mode (`--demo`), the changes stay in memory while the application runs. The Home list does not show them.
