using HyperVmware.Manage;
using HyperVmware.Models;
using HyperVmware.Models.Disks;

namespace HyperVmware.Services.Disks;

/// <summary>
/// The disk service for demo mode (--demo). It does not use Hyper-V: it keeps sample disk data in memory
/// and changes it as the host would. A disk that it does not know gets sample data from its extension.
/// </summary>
public sealed class DemoVirtualDiskService : VirtualDiskServiceBase
{
    /// <summary>The drive letters that the demo gives to mounted disks, in order.</summary>
    private const string Letters = "HIJKLMNOPQRSTUVWXYZ";

    private readonly object _lock = new();
    private readonly Dictionary<string, VirtualDiskInfo> _disks = new(StringComparer.OrdinalIgnoreCase);
    private readonly TimeSpan _delay;
    private readonly IReadOnlyList<VmDiskReference> _references;

    /// <summary>
    /// Makes the demo service.
    /// </summary>
    /// <param name="delay">The time that a compact or convert operation takes. Null for one second.</param>
    /// <param name="references">The disks that the sample virtual machines use. Null for none.</param>
    public DemoVirtualDiskService(TimeSpan? delay = null, IReadOnlyList<VmDiskReference>? references = null)
    {
        _references = references ?? Array.Empty<VmDiskReference>();
        _delay = delay ?? TimeSpan.FromSeconds(1);
    }

    /// <inheritdoc />
    protected override Task<VirtualDiskInfo> GetInfoCoreAsync(string path, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (!_disks.TryGetValue(path, out VirtualDiskInfo? info))
            {
                info = Sample(path);
                _disks[path] = info;
            }

            return Task.FromResult(info);
        }
    }

    /// <inheritdoc />
    protected override Task<bool> ExistsCoreAsync(string path, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult(_disks.ContainsKey(path));
        }
    }

    /// <inheritdoc />
    protected override async Task CompactCoreAsync(VirtualDiskInfo disk, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        await RunStepsAsync("Compacting the disk", progress, cancellationToken);

        // A fixed disk keeps its file size. The demo gives back about a third of the other files.
        long size = disk.Type == VirtualDiskType.Fixed ? disk.FileSize : disk.FileSize * 62 / 100;
        Store(disk with { FileSize = size, FragmentationPercent = 0 });
    }

    /// <inheritdoc />
    protected override async Task ConvertCoreAsync(
        VirtualDiskInfo disk, VirtualDiskConversion conversion, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        await RunStepsAsync("Converting the disk", progress, cancellationToken);
        long size = conversion.Type == VirtualDiskType.Fixed ? disk.MaxInternalSize : disk.FileSize;
        Store(new VirtualDiskInfo(conversion.TargetPath, conversion.Format, conversion.Type, disk.MaxInternalSize, size, null) { FragmentationPercent = 0 });
    }

    /// <inheritdoc />
    protected override Task<VirtualDiskUse> GetUseCoreAsync(string path, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult(VirtualDiskUse.Find(path, _references, p => (_disks.GetValueOrDefault(p) ?? Sample(p)).ParentPath));
        }
    }

    /// <inheritdoc />
    protected override async Task CreateCoreAsync(VirtualDiskCreation creation, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        await RunStepsAsync("Making the disk", progress, cancellationToken);
        long size = creation.ParentPath is { } parent ? (await GetInfoCoreAsync(parent, cancellationToken)).MaxInternalSize : creation.SizeBytes;
        Store(Sample(creation.Path) with
        {
            Type = creation.Type,
            MaxInternalSize = size,
            MinInternalSize = VirtualDiskRules.MinBytes,
            FileSize = creation.Type == VirtualDiskType.Fixed ? size : 4L << 20,
            ParentPath = creation.ParentPath,
            FragmentationPercent = 0,
        });
    }

    /// <inheritdoc />
    protected override async Task ResizeCoreAsync(
        VirtualDiskInfo disk, long sizeBytes, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        await RunStepsAsync("Changing the size of the disk", progress, cancellationToken);
        Store(disk with { MaxInternalSize = sizeBytes, FileSize = disk.Type == VirtualDiskType.Fixed ? sizeBytes : disk.FileSize });
    }

    /// <inheritdoc />
    protected override async Task MergeCoreAsync(
        VirtualDiskInfo child, VirtualDiskInfo parent, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        await RunStepsAsync("Merging the disk into its parent", progress, cancellationToken);
        Store(parent with { FileSize = Math.Min(parent.FileSize + child.FileSize, parent.MaxInternalSize), MaxInternalSize = child.MaxInternalSize });
        lock (_lock)
        {
            _disks.Remove(child.Path);
        }
    }

    /// <inheritdoc />
    protected override async Task ReconnectCoreAsync(string path, string parentPath, bool ignoreMismatch, CancellationToken cancellationToken)
    {
        VirtualDiskInfo disk = await GetInfoCoreAsync(path, cancellationToken);
        Store(disk with { Type = VirtualDiskType.Differencing, ParentPath = parentPath, ReadProblem = null });
    }

    /// <inheritdoc />
    protected override Task<VirtualDiskMount> MountCoreAsync(string path, bool readOnly, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            var used = new HashSet<string>(_disks.Values.SelectMany(d => d.DriveLetters), StringComparer.OrdinalIgnoreCase);
            string letter = Letters.Select(c => $"{c}:").FirstOrDefault(l => !used.Contains(l))
                ?? throw new HyperVServiceException("No drive letter is free.");
            _disks[path] = _disks[path] with { IsMounted = true, DriveLetters = new[] { letter } };
            return Task.FromResult(new VirtualDiskMount(path, readOnly, new[] { letter }));
        }
    }

    /// <inheritdoc />
    protected override Task UnmountCoreAsync(string path, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (!_disks.TryGetValue(path, out VirtualDiskInfo? info) || !info.IsMounted)
            {
                throw new HyperVServiceException("The disk is not mounted on the host.");
            }

            _disks[path] = info with { IsMounted = false, DriveLetters = Array.Empty<string>() };
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Makes sample data for a disk from its extension: a dynamic VHDX of 127 GB, a dynamic VHD of 40 GB,
    /// or a differencing disk for a snapshot file (.avhd or .avhdx).
    /// </summary>
    /// <param name="path">The disk file path.</param>
    /// <returns>The sample data.</returns>
    private static VirtualDiskInfo Sample(string path)
    {
        VirtualDiskFormat format = VirtualDiskRules.FormatOf(path);
        bool snapshot = path.EndsWith(".avhdx", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".avhd", StringComparison.OrdinalIgnoreCase);
        long max = format == VirtualDiskFormat.Vhd ? 40L << 30 : 127L << 30;
        return new VirtualDiskInfo(
            path,
            format,
            snapshot ? VirtualDiskType.Differencing : VirtualDiskType.Dynamic,
            max,
            snapshot ? 3L << 30 : max / 7,
            snapshot ? ParentOf(path, format) : null)
        {
            FragmentationPercent = 12,
            BlockSize = format == VirtualDiskFormat.Vhd ? 2L << 20 : 32L << 20,
            LogicalSectorSize = 512,
            PhysicalSectorSize = format == VirtualDiskFormat.Vhd ? 512 : 4096,
            MinInternalSize = max / 4,
        };
    }

    /// <summary>
    /// Gives the parent of a sample snapshot file: Hyper-V names a snapshot disk "parent_GUID.avhdx".
    /// </summary>
    /// <param name="path">The snapshot file path.</param>
    /// <param name="format">The format of the snapshot file.</param>
    /// <returns>The parent file path.</returns>
    private static string ParentOf(string path, VirtualDiskFormat format)
    {
        int end = path.LastIndexOf('_');
        if (end < 0)
        {
            end = path.LastIndexOf('.');
        }

        return path[..end] + VirtualDiskRules.Extension(format);
    }

    /// <summary>
    /// Waits for the operation time and reports the progress in four steps.
    /// </summary>
    /// <param name="step">The progress text.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes after the operation time.</returns>
    private async Task RunStepsAsync(string step, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        for (int percent = 0; percent < 100; percent += 25)
        {
            progress?.Report(new VmTransferProgress(percent, step));
            await Task.Delay(_delay / 4, cancellationToken);
        }

        progress?.Report(new VmTransferProgress(100, step));
    }

    /// <summary>
    /// Keeps the data of a disk.
    /// </summary>
    /// <param name="disk">The disk data.</param>
    private void Store(VirtualDiskInfo disk)
    {
        lock (_lock)
        {
            _disks[disk.Path] = disk;
        }
    }
}
