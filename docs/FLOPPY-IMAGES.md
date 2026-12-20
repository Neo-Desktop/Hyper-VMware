# Floppy disk images

The Hyper-V floppy drive uses only .vfd files with a 720 KB or a 1.44 MB disk. Hyper-VMware accepts more image formats and sizes. It writes a .vfd copy of the image, and then puts the copy into the drive. For the steps, see [VM-SETTINGS.md](VM-SETTINGS.md#33-use-a-floppy-disk) and [CONSOLE.md](CONSOLE.md).

## 1. Formats

| Format | Extensions | Notes |
|---|---|---|
| Raw sector image | .vfd, .img, .ima, .flp, .dsk | Hyper-V, Virtual PC, VMware, WinImage, QEMU, VirtualBox and dd use this format. |
| ImageDisk | .imd | Software archives use this format for old disks. Only disks with 512-byte sectors are accepted. |
| WinImage compressed image | .imz, .zip | A ZIP file. The application uses the first file in it with a floppy image extension. |
| gzip compressed image | .gz | For example, boot.img.gz. |

The application identifies the format from the first bytes of the file, not from the extension. The extension must be one of the extensions in the table, so that the settings page can find typing errors.

## 2. Sizes

| Disk | Layout (cylinders, heads, sectors on each track) | Result |
|---|---|---|
| 720 KB, 1.44 MB | 80, 2, 9 / 80, 2, 18 | A .vfd file is used as it is. An image of another format is copied. |
| 360 KB | 40, 2, 9 | Goes into a 720 KB disk. The sector order does not change, thus all guests can read it. |
| 160 KB, 180 KB, 320 KB | 40, 1, 8 / 40, 1, 9 / 40, 2, 8 | Goes into a 720 KB disk. Each sector keeps its cylinder, head and sector number. |
| 1.2 MB | 80, 2, 15 | Goes into a 1.44 MB disk. Each sector keeps its cylinder, head and sector number. |
| 1.68 MB (DMF), 1.72 MB, 2.88 MB | 80, 2, 21 / 82, 2, 21 / 80, 2, 36 | Not possible. The Hyper-V disk has too few sectors on each track. |

The size comes from the FAT boot sector when the boot sector agrees with the file. Thus an image that is shorter than its disk (some tools do not write the empty sectors at the end) is accepted. The missing sectors are zero. When the file has no correct boot sector, the file must have the exact size of a disk in the table.

**Caution:** For 160 KB, 180 KB, 320 KB and 1.2 MB disks, the guest must use the layout in the boot sector of the disk. DOS, Windows 3.x, Windows 9x in DOS mode, the BIOS and boot loaders do this. The floppy drivers of Windows NT and later, and of Linux, use the layout of the Hyper-V disk. These drivers can read wrong sectors from such a disk. Use these sizes for DOS-era guests only.

## 3. The .vfd copy

- The copy is in the same folder as the image. Its name is the image name with ".vfd" added, for example dos622.img.vfd.
- When the copy exists with the same contents, the application uses it and does not write it again.
- The application writes a temporary file first, then replaces the copy. A failed write does not leave a damaged copy.
- The application writes the copy before it changes the virtual machine. When the conversion fails, no setting changes.
- For a remote host, the application writes through the administrative share of the host, for example \\\\hv01\\D$. Your account must have write access to that share.
- "Create a new blank floppy image" makes only .vfd files, because Hyper-V makes the new disk.

## 4. Code

| Class | Location | Task |
|---|---|---|
| `FloppyGeometry` | src/HyperVmware.Conversion/Floppy | The disk layouts and the read of the FAT boot sector. |
| `FloppyImageFormat` | src/HyperVmware.Conversion/Floppy | The base class of the formats. It identifies a file and reads it. |
| `RawFloppyFormat`, `ImageDiskFormat` | src/HyperVmware.Conversion/Floppy | The image formats. |
| `CompressedFloppyFormat`, `ZipFloppyFormat`, `GzipFloppyFormat` | src/HyperVmware.Conversion/Floppy | The compressed formats. The base class reads the image in the compressed file with the other formats. |
| `VirtualFloppyDisk` | src/HyperVmware.Conversion/Floppy | Puts the sectors into a Hyper-V disk and writes the .vfd copy. |
| `WmiVmSettingsService` | src/HyperVmware/Services/Settings | Calls `VirtualFloppyDisk.Prepare` before it changes the virtual machine. |

To add a format, make a subclass of `FloppyImageFormat` (or of `CompressedFloppyFormat` for a compressed file), and add it to `FloppyImageFormat.All` before `Raw`. The file dialogs and the settings page get the new extensions from `FloppyImageFormat.AllExtensions`.

The tests are in tests/HyperVmware.Conversion.Tests/FloppyTests.cs. They run on Linux and on Windows.

## 5. Performance

`FloppyBenchmarks` in bench/HyperVmware.Benchmarks measures the conversion with synthetic disks of random bytes:

```
dotnet run -c Release --project bench/HyperVmware.Benchmarks -- --filter '*FloppyBenchmarks*'
```

Results on a small Linux cloud computer (short job):

| Step | 180 KB disk | 1.2 MB disk |
|---|---|---|
| Convert, one block copy for each track (used) | 0.17 ms | 0.28 ms |
| Convert, one copy for each sector | 0.12 ms | 0.30 ms |
| Read a raw image | 0.05 ms | 0.31 ms |
| Read a gzip image | 0.19 ms | 2.7 ms |

The two copy methods have almost the same time. The track copy is used because it has less code. The read of a raw image uses one array of the file length. A buffer that grows took 1.2 ms and 3.7 MB of memory for the 1.2 MB disk. With one array, the read takes 0.31 ms and 1.2 MB.
