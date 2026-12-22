# Easy Install: Technical Details

For the user procedures, see [NEW-VM-WIZARD.md](NEW-VM-WIZARD.md).

## 1. Components

| Component | Project | Function |
|---|---|---|
| `GuestOsCatalog`, `GuestOsDetector` | `HyperVmware.EasyInstall` | The known operating systems with their recommended hardware. The detection from the disc label, the root folder and the Windows image list. |
| `IsoInspector`, `WimReader` | `HyperVmware.EasyInstall` | Read the installer disc. Windows discs use UDF; Linux discs use ISO 9660. The reader reads only the descriptors, the root folder and the XML of `install.wim` or `install.esd`. |
| `IsoImageWriter` | `HyperVmware.EasyInstall` | Writes the answer disc: ISO 9660 with Joliet names, all files in the root folder. |
| `AnswerFileGenerator` and subclasses | `HyperVmware.EasyInstall` | Write the answer files. See section 3. |
| `ShaCrypt` | `HyperVmware.EasyInstall` | SHA-512 crypt (`$6$`) hashes for the Linux passwords. |
| `BootCommand` | `HyperVmware.EasyInstall` | The keys to type at the installer boot menu. |
| `NewVmDraft`, `NewVmPlan` | `HyperVmware.EasyInstall` | The wizard data, the page checks and the final plan. |
| `VmProvisionerBase` | `HyperVmware.EasyInstall` | The order of the creation steps, the progress, the clean-up after an error and the boot command. |
| `WmiVmProvisioner` | `HyperVmware` | The Hyper-V operations through WMI. |
| `DemoVmProvisioner` | `HyperVmware` | Sample operations for `--demo`. |
| `NewVmWizardViewModel` and the page view models | `HyperVmware` | The wizard pages. |

The `HyperVmware.EasyInstall` library has no Windows dependencies. Its tests (`tests/HyperVmware.EasyInstall.Tests`) run on Linux.

## 2. Class design

- `AnswerFileGenerator.Generate` is a template method. It validates the data, then calls `BuildFiles` and `GetBootCommand` of the subclass.
- `LinuxAnswerFileGenerator` holds the Linux name rules and the password hash. `UbuntuAutoinstallGenerator` and `KickstartGenerator` inherit from it.
- `VmProvisionerBase.CreateAsync` is a template method. It holds the step order and the clean-up. `WmiVmProvisioner` and `DemoVmProvisioner` give the operations. The tests use a fake subclass.
- `WizardPageViewModel` is the base class of the six pages. Each page gives a title, a description, a visibility rule and a check.

## 3. Answer discs

| Family | Disc label | Files | How the installer finds the disc |
|---|---|---|---|
| Windows | `EASYINSTALL` | `autounattend.xml` | Windows Setup looks at the root of all removable drives. |
| Ubuntu | `CIDATA` | `user-data`, `meta-data` | cloud-init (NoCloud data source) looks for the label `CIDATA`. |
| Red Hat family | `OEMDRV` | `ks.cfg` | Anaconda looks for `ks.cfg` on a volume with the label `OEMDRV`. |

The writer pads the Joliet label with UCS-2 spaces (`00 20`). Some ISO libraries pad with single-byte spaces. Linux then reads the label as `CIDATA` followed by wrong characters, and cloud-init does not find the disc.

### 3.1 Windows (`autounattend.xml`)

| Pass | Settings |
|---|---|
| windowsPE | Language and input locale. Disk 0 is erased. UEFI: EFI (100 MB, FAT32), MSR (16 MB), Windows (rest, NTFS). BIOS: System (100 MB, NTFS, active), Windows (rest, NTFS). The image: `/IMAGE/INDEX` when the index is known. The product key: the key of the user, or else the generic key of the edition when the index is not known. Windows 11: the `LabConfig` value `BypassTPMCheck` when there is no virtual TPM, `BypassSecureBootCheck` when Secure Boot is off, and `BypassRAMCheck` when the memory is less than 4096 MB. |
| specialize | Computer name and time zone. |
| oobeSystem | Locale. OOBE pages hidden. A local account in the Administrators group. Windows Server: the same password for Administrator. One automatic logon (optional). |

The passwords use the encoding of Windows System Image Manager: Base64 of the UTF-16 text of the password followed by `Password` or `AdministratorPassword`.

The edition list comes from the XML of `sources\install.wim` or `sources\install.esd`. When the wizard cannot read it, it uses the catalog: the generic keys of the client editions, or the image indexes of the server editions (1 Standard Core, 2 Standard Desktop, 3 Datacenter Core, 4 Datacenter Desktop).

### 3.2 Ubuntu (`user-data`)

The `autoinstall` key sets the locale, the keyboard, the time zone, the identity (with a SHA-512 crypt password), the OpenSSH server, the LVM storage layout and a reboot at the end. A late command installs `linux-cloud-tools-virtual` (the Hyper-V daemons). The installation continues when the network is not available.

### 3.3 Red Hat family (`ks.cfg`)

Text mode, the license agreement, language, keyboard, time zone, DHCP network with the host name, a locked root account, a user in the `wheel` group with a SHA-512 crypt password, automatic partitioning of the whole disk, and `@core` with `hyperv-daemons`.

## 4. Boot commands

`VmProvisionerBase` types the boot command after the start through `Msvm_Keyboard.TypeText` and `Msvm_Keyboard.TypeKey`. The text form is the same as the Packer `boot_command`: `<enter>`, `<up>`, `<f10>`, `<waitN>` and others.

| Family | Command | Reason |
|---|---|---|
| Windows | `<wait2><spacebar><wait>...` (6 times) | The "Press any key to boot from CD or DVD" prompt. |
| Ubuntu | `<wait10>c<wait2>linux /casper/vmlinuz autoinstall ---<enter><wait>initrd /casper/initrd<enter><wait>boot<enter>` | Subiquity asks for a confirmation unless the kernel command line contains `autoinstall`. |
| Red Hat family | `<wait10><up><enter>` | The default boot entry tests the disc first. The first entry installs. |

If the boot command fails, the virtual machine stays. The wizard shows a warning with the command, so that the user can type it in the console.

## 5. Creation steps (WMI)

| Step | WMI operation |
|---|---|
| Write the answer disc | File write to the host. Remote host: the administrative share `\\host\X$`. |
| Define the virtual machine | `Msvm_VirtualSystemManagementService.DefineSystem` with `ElementName`, `VirtualSystemSubType` (`Microsoft:Hyper-V:SubType:1` or `:2`), the data roots, `SecureBootEnabled`, `SecureBootTemplateId` and `Notes`. |
| Memory and processors | `ModifyResourceSettings` on `Msvm_MemorySettingData` and `Msvm_ProcessorSettingData`. `LimitCPUID` is true when the plan has `CompatibilityForOlderOperatingSystems`. |
| Virtual TPM | `Msvm_SecurityService.SetKeyProtector` with a new local key protector, then `ModifySecuritySettings` with `TpmEnabled`. The class `WmiVmSecurity` does this for the wizard and for the settings dialog. |
| Virtual hard disk | Not for an existing disk. `Msvm_ImageManagementService.CreateVirtualHardDisk` (type 3 dynamic, format 3 VHDX). |
| Disk and DVD drives | `AddResourceSettings` with the default settings of the primordial resource pools. Generation 2: a SCSI controller with the disk at location 0, the DVD at 1 and the answer disc at 2. Generation 1: the disk at IDE 0:0, the DVD at IDE 1:0 and the answer disc at IDE 1:1. |
| Network | `AddResourceSettings`: a synthetic Ethernet port (`Microsoft:Hyper-V:Synthetic Ethernet Port`), or an emulated port (`Microsoft:Hyper-V:Emulated Ethernet Port`) for a legacy adapter, then an Ethernet connection to the `Msvm_VirtualEthernetSwitch`. |
| Boot order | Generation 2: `BootSourceOrder` sorted by the SCSI location in `FirmwareDevicePath` (disk, DVD, network). Generation 1: `BootOrder` = hard disk, CD, network, floppy. Then `ModifySystemSettings`. |
| Start | `Msvm_ComputerSystem.RequestStateChange(2)`. |

The disk is first in the boot order. The empty disk does not start, so the firmware starts the DVD. After the installation, the disk starts, and the installer does not start again.

A method that returns 4096 starts a job. The provisioner waits until `JobState` is 7 (completed). If a step fails before the start, the provisioner calls `DestroySystem` and deletes the disk and the answer disc.

### Detection of older Windows discs

Discs older than Windows Vista have no `sources` folder. `GuestOsDetector` uses the root entries:

| Root entries | Profile |
|---|---|
| `WIN95`, `WIN98` or `WIN9X` | Windows 9x (95, 98, Me) |
| `I386` and `WIN51` | Windows XP or Server 2003 |
| `I386` and `CDROM_NT.5` or `CDROM_IP.5` | Windows 2000 |
| `I386` only | Windows NT 4.0 |

## 6. Performance

The creation is limited by Hyper-V, not by the application. The application parts are small:

- `IsoInspector` reads some kilobytes of a disc image of some gigabytes: the descriptors, the root folder and the WIM XML (less than 1 MB).
- `IsoImageWriter` writes a disc of less than 100 KB in memory.
- `ShaCrypt` uses one pooled buffer for its 5000 rounds. One hash takes approximately 4 ms on a 2-core cloud computer. An answer disc takes less than 0.1 ms to write, and less than 0.1 ms to read back.
