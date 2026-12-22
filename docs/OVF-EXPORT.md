# Export to OVF

You can export a Hyper-V virtual machine to an OVF package. VMware Workstation, VMware ESXi, VirtualBox and other products can import the package. To export a virtual machine for a different Hyper-V host, see [EXPORT-IMPORT.md](EXPORT-IMPORT.md).

For the design, the hardware mapping, the benchmark and the tests, see [OVF-EXPORT-DETAILS.md](OVF-EXPORT-DETAILS.md).

## 1. Before you start

- Shut down the virtual machine. A virtual machine that runs, or that has a saved state, cannot be exported.
- If the guest uses BitLocker with the virtual TPM, get the recovery key or turn off BitLocker. The package does not have the TPM.
- If the guest is Linux, make sure that its initial RAM disk has the `ahci` driver. Most distributions have it. On RHEL, Fedora and similar systems, run `sudo dracut --force --add-drivers "ahci e1000e"`.

## 2. Export a virtual machine

1. Select the virtual machine in the library, or open its tab.
2. Click File > Export to OVF.
3. Read the summary and the yellow notes. The notes tell which parts the package does not have.
4. Type the path of the file on the host. You can also click Browse and select the folder.
5. Select the format:

   | Format | Result |
   |---|---|
   | One file (.ova) | All parts are in one file. This is the easiest format to copy. |
   | A descriptor (.ovf) | The descriptor, the manifest and one `.vmdk` file for each disk, in the same folder. |

6. Make sure that the guest operating system is correct. Hyper-V does not know it, so the application selects a type from the name of the virtual machine.
7. Click Export.

The dialog shows the progress. To stop the export, click Stop. When an export fails or stops, the application deletes the files that it made. The export does not change the virtual machine, and it does not replace files.

## 3. Import the package in VMware or VirtualBox

- **VMware Workstation:** Click File > Open and select the `.ova` or `.ovf` file.
- **VMware ESXi:** Click Create / Register VM > Deploy a virtual machine from an OVF or OVA file.
- **VirtualBox:** Click File > Import Appliance. For a generation 2 virtual machine, turn on EFI in the settings before the first start. VirtualBox does not read this setting from the package.

After the import, install VMware Tools or the VirtualBox Guest Additions, and set the IP settings of the network adapters again. The guest sees new adapters.

## 4. Limits

- The package has the current state of the disks. It does not have the snapshots.
- Physical disks, VHD Sets (`.vhds`), the virtual TPM, GPU partitions, assigned PCI devices, Fibre Channel adapters, floppy disks and serial ports are not in the package.
- CD/DVD drives are empty in the package.
- OVF has no dynamic memory. The package has the startup memory.
- The package does not have the MAC addresses and the VLAN settings.
- A disk with 4096-byte logical sectors cannot be exported, because VMware does not support it.
- For a remote host, the disk data goes from the host to this computer and back, through the administrative shares (`\\host\D$`). For a large disk, run the application on the host.

## 5. Troubleshooting

| Message or problem | Cause | Remedy |
|---|---|---|
| "Shut down the virtual machine, then export it" | The virtual machine is not off. | Shut down the guest. Then open the dialog again. |
| "The virtual machine has a saved state" | A part of the data is in the saved memory. | Start the virtual machine and shut it down. |
| "Cannot open the disk ..." | A different program uses the disk, or a file of the snapshot chain is missing. | Close the program, or repair the chain in Hyper-V. |
| "The parent disk ... changed after the snapshot" | The parent disk was changed outside Hyper-V. | Repair the chain in Hyper-V. |
| "The file ... is already on the host" | The export does not replace files. | Select a different name or folder. |
| Windows stops with INACCESSIBLE_BOOT_DEVICE | Windows does not start the SATA driver, because it did not use it before. | Start Windows in Safe Mode one time from the recovery menu. |
| Linux stops and does not find its root disk | The initial RAM disk does not have the `ahci` driver. | Do the Linux step in section 1, then export again. |
| The guest of a generation 2 virtual machine finds no boot disk | The new firmware does not know the boot entry of the guest. | Select the boot file of the guest in the firmware menu, for example `\EFI\debian\shimx64.efi`. |
