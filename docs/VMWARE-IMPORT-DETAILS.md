# Import VMware and OVF Virtual Machines: Design

This document gives the design of the VMware and OVF import. For the procedure, see [VMWARE-IMPORT.md](VMWARE-IMPORT.md).

## 1. Parts

The library `src/HyperVmware.Conversion` has no Windows dependencies, so the tests run on Linux and Windows. It uses DiscUtils (LTRData 1.0.93) to read VMDK files and to write VHDX files.

| Class | Function |
|---|---|
| `Import/ForeignVmReader` | The base class of the readers. `Load` selects the reader from the file extension and changes read errors to `ConversionException`. `Probe` opens each disk to get its size and to find missing files before the import. |
| `Vmware/VmxDocument` | Parses a `.vmx` file: `key = "value"` lines, VMware escapes (`|22`), and the `.encoding` key. |
| `Vmware/VmxReader` | Reads a `.vmx` file into a `ForeignVm`. |
| `Vmware/VmdkReader` | Reads one `.vmdk` file into a `ForeignVm` with default hardware. |
| `Vmware/VmdkDescriptor` | Reads the text descriptor of a VMDK file (separate, or embedded in a sparse file). |
| `Vmware/VmwareGuestOs` | Maps a VMware guest identifier to a `GuestOsFamily`. |
| `Ovf/OvfReader` | Reads an OVF 1.x or 2.0 descriptor into a `ForeignVm`. It matches elements by local name, so the namespaces of different tools give the same result. |
| `Ovf/OvfPackage` | The files of a package. `OvfDirectoryPackage` reads a folder. `OvaPackage` reads a tar file in place. Both refuse file names outside the package (`..`, full paths). |
| `Ovf/TarArchive` | Lists the files of a tar file (ustar, GNU long names, pax, base-256 sizes). It reads only the headers. |
| `Ovf/OvfManifest` | Parses a `.mf` file (SHA1, SHA256, SHA512) and checks the files with `IncrementalHash`. |
| `Disks/DiskImageSource` | Opens a source disk. `VmdkFileSource` follows the snapshot chain (`parentFileNameHint`) through its base class `ChainedFileSource`. `VmdkStreamSource` opens a disk in an OVA file through `StreamWindow`. |
| `Disks/VhdxDiskConverter` | Writes a dynamic VHDX file from a source disk (section 4). |
| `Import/ForeignImportPlan` | Maps a `ForeignVm` and the choices of the user (`ForeignImportSettings`) to a `NewVmPlan` and a list of disk conversions (section 3). |
| `Import/ForeignVmImporter` | Runs the import (section 2). Its base class `HostConversion` has the clean-up and the progress. Demo mode uses the subclass `DemoForeignVmImporter`. |
| `Import/HostFileMap` | Changes a host path to a path that this computer can open: the same path, or the administrative share of a remote host. |

The application uses these parts:

| Class | Function |
|---|---|
| `ViewModels/ForeignImportDialogViewModel` | The dialog. It is a subclass of `OperationDialogViewModelBase`, as the Export and Import dialogs. |
| `Views/ForeignImportDialog` | The window. It is a subclass of `TransferDialogWindow`, and uses `TransferFooter`. |
| `Services/Provisioning/DemoForeignVmImporter` | Demo mode: a sample source, and progress without files. |
| `App.CreateForeignImporter` | Makes the importer with the provisioner of the New Virtual Machine wizard (`VmProvisionerFactory`). |

### 1.1 Changes to the provisioning library

The import uses the same `IVmProvisioner` as the New Virtual Machine wizard. Thus the WMI code that makes a virtual machine is in one place. These changes make this possible:

| Change | Function |
|---|---|
| `NewVmPlan.ExistingDisks` | Attaches existing VHDX files in boot order. When the list has items, the provisioner does not make a new disk, and does not delete the disks after an error. |
| `NewVmPlan.NetworkAdapters`, `PlannedNetworkAdapter` | Adds more than one adapter, each with its switch (or not connected) and an optional static MAC address. `SwitchName` stays for the wizard. |
| `VmProvisionerBase.ConnectNetworkAsync` | Takes a `PlannedNetworkAdapter`. |
| `WmiVmProvisioner.AttachStorageAsync` | Generation 2: disks at SCSI 0 to n-1, DVD at n. Generation 1: disks at IDE 0:0 and 0:1, DVD at IDE 1:0, more disks on a new SCSI controller. |
| `HostPath.GetFolder`, `GetFileName`, `GetFileNameWithoutExtension` | Path parts for host paths, also on Linux. |

## 2. Import steps

1. Validate the plan. Make sure that no target VHDX file exists. The import never replaces a file.
2. Check the manifest (only for a package with a manifest, when the user selects it). 0 to 10 %.
3. Convert each disk to `<location>\<name>\Virtual Hard Disks\<name>.vhdx` (more disks: `<name>_1.vhdx`, ...). 10 to 90 %, a share for each disk by its size.
4. Run `IVmProvisioner.CreateAsync`: define the virtual machine, set memory and processors, attach the disks and a DVD drive, add the adapters, set the boot order, and start it (as an option). 90 to 100 %.

When a step fails or the user stops the import, the importer deletes the VHDX files that it made. The provisioner deletes the virtual machine.

## 3. Hardware mapping

| Source | Hyper-V |
|---|---|
| `firmware = "efi"` (VMX), `vmw:Config firmware=efi` (OVF) | Generation 2. Otherwise generation 1. |
| `uefi.secureBoot.enabled` (VMX), `bootOptions.efiSecureBootEnabled` (OVF) | Secure Boot on: the Windows template for Windows guests, the UEFI certificate authority template for other guests. Off when the source has it off. |
| `memsize` (VMX), resource type 4 with `AllocationUnits` (OVF) | Static memory, rounded up to an even number of megabytes. |
| `numvcpus` (VMX), resource type 3 (OVF) | Virtual processors. The dialog limits the value to the processors of the host. |
| `ide`, `sata`, `scsi`, `nvme` disks (VMX), resource type 17 (OVF) | VHDX disks. The boot disk is first: `bios.hddOrder` (VMX), the first disk (OVF), else the first disk in the order IDE, SATA, SCSI, NVMe. The user can select a different boot disk. |
| `ethernetN` (VMX), resource type 10 (OVF) | Synthetic network adapters. The network name is the ESXi port group, the Workstation network (`NAT`, `Host-only`, `Bridged`, `VMnetN`) or the OVF connection. |
| MAC address | Kept only with "Keep the MAC addresses". |
| `annotation` (VMX), `AnnotationSection` (OVF) | Notes, with a line that tells the source file. |
| `vhv.enable` (VMX), `nestedHVEnabled` (OVF) | A note: turn on nested virtualization with `Set-VMProcessor -ExposeVirtualizationExtensions`. |
| CD/DVD, USB, sound, serial, parallel, floppy, TPM, shared folders | Not copied. The reader adds a note for each one. |

## 4. Disk conversion

`VhdxDiskConverter.Convert` does these steps:

1. Get the extents of the source content. For a sparse or stream-optimized disk, an extent is an allocated grain range. For a flat disk, the extent is the full disk.
2. Read each extent in chunks of 4 MiB.
3. Test each 1 MiB slice of the chunk with `IndexOfAnyExcept(0)` (vectorized). Write only the slices that have data. A new dynamic VHDX reads zeros where no block is allocated.

The VHDX block size is 32 MiB (the Hyper-V default) for most guests, and 1 MiB for Linux guests, as Microsoft recommends for ext4.

DiscUtils.Vmdk.Disk version 1.0.93 cannot open a snapshot chain (it gives a `NullReferenceException`). Thus `ChainedFileSource` opens each `DiskImageFile` and stacks the layers with `OpenContent(parent)`. A relative parent hint is in the folder of the child. An ESXi path or a path of a different computer becomes the file name in the folder of the child.

### 4.1 Benchmark

`bench/HyperVmware.Benchmarks/ConversionBenchmarks.cs` compares the converter with a full copy (all bytes into a 32 MiB-block VHDX). It uses synthetic disks: "sparse" is a 2 GiB sparse VMDK with 256 MiB of random data in 64 places. "flat" is a 1 GiB flat VMDK with 64 MiB of random data in 16 places. Run it with:

```
dotnet run -c Release --project bench/HyperVmware.Benchmarks -- --filter *Conversion*
```

Result on a 4-core Linux container (BenchmarkDotNet short job, .NET 8):

| Disk | Read size | Converter | Full copy | Ratio |
|---|---|---|---|---|
| sparse | 1 MiB | 129 ms | 538 ms | 0.24 |
| sparse | 4 MiB | 137 ms | 583 ms | 0.24 |
| flat | 1 MiB | 339 ms | 359 ms | 0.95 |
| flat | 4 MiB | 239 ms | 288 ms | 0.83 |

The converter reads only the allocated data, so a sparse disk is about 4 times faster. Reads of 4 MiB are faster than reads of 1 MiB for flat disks. The zero test in 1 MiB slices keeps the VHDX file small: for the flat disk with 1 MiB blocks, the VHDX file is 68 MiB, not 1 GiB.

## 5. Tests

| Project | Tests |
|---|---|
| `tests/HyperVmware.Conversion.Tests` | The VMX parser and reader, the VMDK reader, the OVF reader (folder and OVA), the tar reader (ustar, GNU, pax), the manifest check, the conversion of each VMDK type, a stream-optimized disk and a snapshot chain from qemu-img (in `Fixtures`), the mapping and the import steps with a recording provisioner. They run on Linux and Windows (`conversion.yml`). |
| `tests/HyperVmware.EasyInstall.Tests` | Existing disks, more than one adapter, MAC address rules and the new `HostPath` methods. |
| `tests/HyperVmware.Tests` | The dialog view model with the demo importer. |

The test disks of the readers and the converter are made by DiscUtils during the tests. The fixtures from qemu-img make sure that the reader also accepts files from a different writer.

## 6. Manual test on a Hyper-V host

1. Import a VMware Workstation Windows 11 virtual machine (UEFI, Secure Boot, NVMe disk). Make sure that it is generation 2 with the Windows Secure Boot template, and that Windows starts.
2. Import an Ubuntu virtual machine with a snapshot. Make sure that the guest starts with the current state.
3. Import an OVA from ESXi (`ovftool`). Make sure that the manifest check passes, and that the disks are VHDX files in the new folder.
4. Import a BIOS virtual machine with a SCSI system disk and a SATA data disk. Make sure that it is generation 1 and starts from IDE 0:0.
5. Stop an import during the disk conversion. Make sure that no VHDX file and no virtual machine stay.
6. Do step 3 on a remote host.
