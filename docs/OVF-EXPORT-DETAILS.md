# Export to OVF: Design

This document gives the design of the OVF export. For the procedure, see [OVF-EXPORT.md](OVF-EXPORT.md).

## 1. Parts

The export uses the library `src/HyperVmware.Conversion`, as the import does. The library has no Windows dependencies.

| Class | Function |
|---|---|
| `Disks/HyperVDiskSource` | Opens a VHD or VHDX disk with its snapshot chain. It makes sure that the identifier of each parent is correct. Its base class `ChainedFileSource` follows the chain. `VmdkFileSource` has the same base class. |
| `Disks/StreamOptimizedVmdkWriter` | Converts a disk to a stream-optimized VMDK file (section 4). |
| `Disks/HashingWriteStream` | Calculates the SHA-256 hash of a file during the write. |
| `Export/ExportMachine` | The virtual machine after the mapping to VMware hardware. |
| `Export/VmwareDriveLayout` | Gives each drive a place on an IDE or SATA controller. |
| `Export/VmwareGuestType` | The guest operating system types of VMware, and the suggestion from the name of the virtual machine. |
| `Export/OvfExportPlan` | One export: the target path, the guest type and the names of the files. |
| `Export/OvfDescriptor` | Makes the OVF 1.1 descriptor. |
| `Export/OvfPackageWriter` | The base class of `OvfFolderWriter` (.ovf) and `OvaFileWriter` (.ova). |
| `Export/OvfExporter` | Runs the export (section 2). Demo mode uses the subclass `DemoOvfExporter`. |
| `Import/HostConversion` | The base class of `OvfExporter` and `ForeignVmImporter`: file access, clean-up and progress. |

In the application, `Services/OvfExport/ExportMachineMapper` changes the settings from `IVmSettingsService` to an `ExportMachine`. `OvfExportDialogViewModel` is the view model of the dialog. `App.CreateOvfExportDialog` connects the parts.

## 2. Export steps

1. Read the settings of the virtual machine again, and make sure that it is off.
2. Open each disk to make sure that its files are good.
3. Make sure that no target file exists.
4. Convert each disk. The files are open with `FileShare.Read`, so Hyper-V cannot start the virtual machine during the export.
5. Write the manifest and the descriptor.

When a step fails or the user stops the export, the exporter deletes the files that it made.

### 2.1 The .ova file

An `.ova` file is a tar archive. The descriptor must be the first file, but it has the sizes of the disk files. These sizes are known only after the conversion. `OvaFileWriter` thus does these steps:

1. Make a descriptor with the largest possible numbers, and keep that much space for it. Keep space for the manifest. Its size is known, because each SHA-256 hash has the same length.
2. Write the disks directly into the archive. Fill the tar header of each disk after its conversion.
3. Go back and write the descriptor and the manifest. Spaces fill the rest of the space for the descriptor.

The export thus needs no temporary disk files. A tar header has 11 octal digits for a size. For a disk file of 8 GiB or more, the header has a base-256 number, as GNU tar writes it.

## 3. Hardware mapping

| Hyper-V | OVF |
|---|---|
| Generation 2, generation 1 | `firmware` = `efi` or `bios`. |
| Secure Boot | `bootOptions.efiSecureBootEnabled`. |
| Processors | All cores in one socket, or equal sockets of at most 64 cores. Windows clients use only two sockets. |
| Nested virtualization | `nestedHVEnabled`. |
| Startup memory | The memory, rounded up to a multiple of 4 MB (a VMware rule). |
| IDE drives | IDE drives at the same place. |
| SCSI drives | SATA (AHCI) drives in the same order, 30 on each controller, at most 120. The Hyper-V SCSI controller has no equal in VMware. Each guest with UEFI support has an AHCI driver. |
| Network adapters | `E1000e`, `E1000` or `PCNet32`. The guest type selects the adapter that the guest has a driver for. The network name is the name of the virtual switch. An adapter without a switch is not connected. |
| Notes | `AnnotationSection`. |
| Guest type | `vmw:osType` and the CIM number. The guest type also selects the virtual hardware version: 14 (ESXi 6.7, Workstation 14) for most guests, 18 for Windows Server 2022, and 20 for Windows 11 and Windows Server 2025. |

The disk file names have only ASCII letters, digits, `.`, `_` and `-`, because the file references of OVF are URIs.

## 4. Disk conversion

`StreamOptimizedVmdkWriter.Convert` does these steps:

1. Get the extents of the source. An extent is an allocated part of the disk.
2. Read the grains (64 KiB) of the extents in batches of 16 MiB.
3. Compress the grains of a batch in parallel. Do not write a grain that has only zeros. Read the next batch at the same time.
4. Write the grains in order. Write a grain table after each 512 grains.
5. Write the grain directory, the footer and the end marker.

The sector numbers of the format have 32 bits, so the compressed file can have at most 2 TB. A larger file gives an error.

### 4.1 Benchmark

`bench/HyperVmware.Benchmarks/OvfExportBenchmarks.cs` compares the compression levels and the number of threads. The synthetic disk is a 4 GiB dynamic VHDX with 256 MiB of data: one half is text-like data, and the other half is random data. Run it with:

```
dotnet run -c Release --project bench/HyperVmware.Benchmarks -- --filter *OvfExport*
```

This is the mean time of 3 iterations on a Linux container with 4 processors:

| Level | 1 thread | 4 threads |
|---|---|---|
| `Fastest` | 3.35 s | 1.09 s |
| `Optimal` | 6.96 s | 2.10 s |
| `SmallestSize` | 18.16 s | 5.46 s |

Each conversion allocates approximately 98 MB, for all levels.

A second measurement used a 300 MiB VHDX disk with program files. `Fastest` made a file of 47 MiB in 0.47 s with 4 threads. `Optimal` made a file of 43 MiB in 1.03 s. `SmallestSize` made a file of 43 MiB in 3.06 s.

The export thus uses `Fastest`, with one thread for each processor. The file is approximately 9 % larger than with `Optimal`, and the conversion takes approximately half of the time.

## 5. Tests

| Project | Tests |
|---|---|
| `tests/HyperVmware.Conversion.Tests` (`ExportTests.cs`) | An export to `.ova` and `.ovf` that the import reads again with the same hardware and disk data, the manifest, VHD and VHDX snapshot chains, wrong and missing parents, clean-up after an error and after Stop, the drive places, the guest type suggestion, the file names and the tar headers. They run on Linux and Windows (`conversion.yml`). |
| `tests/HyperVmware.Tests` (`OvfExportTests.cs`) | The mapping of the Hyper-V settings, and the dialog view model with the demo exporter. |

These checks with other programs were done by hand on Linux. Do them again after a change of the writer or the descriptor:

1. Make a VHDX disk and a VHD disk with `qemu-img convert`, and export them in both formats.
2. Compare each VMDK file with the source: `qemu-img compare`.
3. Check the descriptor against the DMTF schema `dsp8023_1.1.0.xsd` with `xmllint --schema`.
4. Import the `.ova` file with `VBoxManage import`, and compare the imported disks with the source.

## 6. Manual test on a Hyper-V host

1. Export a generation 2 Windows virtual machine to `.ova`. Import it in VMware Workstation. Make sure that Windows starts.
2. Export a generation 2 Ubuntu virtual machine with a snapshot to `.ovf`. Import it in ESXi. Make sure that the guest has the current state.
3. Export a generation 1 virtual machine with a VHD disk. Make sure that it starts in VMware from the IDE disk.
4. Start the virtual machine during an export. Make sure that Hyper-V refuses the start.
5. Stop an export. Make sure that no file stays in the folder.
6. Do step 1 for a virtual machine on a remote host.
