# Import VMware and OVF Virtual Machines

This document is written in ASD-STE100 Simplified Technical English.

It gives the procedure to import a VMware virtual machine, an OVF package or a VMware disk into Hyper-V. For the design, the mapping tables, the benchmark and the tests, see [VMWARE-IMPORT-DETAILS.md](VMWARE-IMPORT-DETAILS.md).

## 1. What you can import

| Source | File to select | Notes |
|---|---|---|
| VMware Workstation, Fusion, Player or ESXi virtual machine | The configuration file (`.vmx`) | The disks must be in the folder of the `.vmx` file, or at the paths in the `.vmx` file. |
| OVF package | The descriptor (`.ovf`) | The disks and the manifest (`.mf`) must be in the same folder. |
| OVA package | The `.ova` file | The import reads the disks in the package. It does not extract them. |
| One VMware disk | The descriptor file (`.vmdk`) | Do not select a data file (`-flat.vmdk`, `-s001.vmdk`). |

All paths are paths on the Hyper-V host, as in the Export and Import dialogs.

## 2. Import a virtual machine

1. Shut down the source virtual machine in VMware. Do not import a running or suspended virtual machine.
2. Click File > Import VMware or OVF Virtual Machine. You can also click the "Import VMware or OVF" tile on the Home tab.
3. In "Import from", type the path of the file on the host, then click Read. For this computer, you can click Browse.
4. Read the summary and the yellow notes. The notes tell which parts the import does not copy.
5. Make sure that the settings are correct:

   | Setting | Default |
   |---|---|
   | Name | The name of the source. |
   | Location | The default virtual machine folder of the host. The virtual machine gets its own folder in it. |
   | Generation | 2 for UEFI firmware, 1 for BIOS firmware. Do not change it, or the guest possibly does not start. |
   | Memory, Processors | The values of the source. |
   | Boot disk | The boot disk of the source. |
   | Networks | A switch for each source network. A switch with the same name is selected first, then the default switch of the host. |
   | Keep the MAC addresses | Off. Select it only when the source will not run again. Two adapters with the same MAC address on one network cause errors. |
   | Check the files against the package manifest | On, when the package has a manifest. |
   | Start the virtual machine after the import | Off. |

6. Click Import. The dialog shows the progress. To stop the import, click Stop.

When the import is complete, the list refreshes and shows the virtual machine. The source files do not change.

## 3. After the import

1. Start the virtual machine and open its console.
2. Remove VMware Tools from the guest. Then install the Guest Additions (VM > Install Guest Additions).
3. Set the IP settings of the network adapters again. The guest sees new adapters.
4. For a Windows guest, activate Windows again if Windows asks.

## 4. Limits

- The import does not copy snapshots. It copies the current state of each disk into one VHDX file.
- The import does not copy USB controllers, sound cards, serial and parallel ports, floppy drives and shared folders. The new virtual machine has an empty DVD drive.
- The import does not import an encrypted VMware virtual machine. Remove the encryption in VMware first.
- An OVF package with compressed disks (`gzip`) or disks in chunks is not supported. Export the package again without these options.
- A generation 1 virtual machine starts only from an IDE disk. The boot disk must not be larger than 2040 GB.
- For a remote host, the disk data goes from the host to this computer and back, through the administrative shares (`\\host\D$`). For a large disk, run the application on the host.
- A Linux guest must have the Hyper-V drivers (`hv_vmbus`, `hv_storvsc`, `hv_netvsc`) in its initial RAM disk. Most current distributions have them.

## 5. Troubleshooting

| Message | Cause | Remedy |
|---|---|---|
| "Type the full path of the file on the host" | The path does not start with a drive letter or `\\`. | Type a full path, for example `D:\VMware\Web01\Web01.vmx`. |
| "Cannot open the disk ..." | A disk file, a data file or a parent disk of a snapshot is missing or damaged. | Copy all files of the virtual machine folder to the host. |
| "The virtual machine is encrypted" | The `.vmx` file has encryption keys. | Remove the encryption in VMware. |
| "The file ... is damaged: its ... hash is not the same as in the manifest" | The package changed after the export, or the copy is not complete. | Copy the package again. |
| "The file ... is already on the host" | A disk of the new virtual machine has the same path as a file on the host. | Type a different name or location. |
| "The host has no virtual switch with the name ..." | The switch was removed after Read. | Click Read again and select a switch. |
| The guest does not start | The generation is not correct, or the guest has no Hyper-V storage driver. | Import again with the default generation. For Linux, add the Hyper-V drivers to the initial RAM disk in VMware first. |

When an import fails or stops, the application deletes the virtual machine and the VHDX files that it made.
