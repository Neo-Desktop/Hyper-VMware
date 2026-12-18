using System.IO;
using HyperVmware.Conversion.Disks;
using HyperVmware.Conversion.Import;
using HyperVmware.Conversion.Model;
using HyperVmware.Conversion.Ovf;
using HyperVmware.EasyInstall.GuestOs;
using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.Services.Provisioning;

/// <summary>
/// The importer of demo mode. It reads a real file on this computer when it exists, and otherwise gives a sample
/// VMware virtual machine. It does not write disk files: each conversion step only shows progress.
/// <see cref="DemoVmProvisioner"/> adds the new virtual machine to the demo list.
/// </summary>
public sealed class DemoForeignVmImporter : ForeignVmImporter
{
    private readonly TimeSpan _stepTime;

    /// <summary>
    /// Makes the demo importer.
    /// </summary>
    /// <param name="stepTime">The time of each sample progress step. Null gives 60 ms. The unit tests use zero.</param>
    public DemoForeignVmImporter(TimeSpan? stepTime = null)
        : base(new DemoVmProvisioner(), new HostFileMap())
    {
        _stepTime = stepTime ?? TimeSpan.FromMilliseconds(60);
    }

    /// <inheritdoc />
    /// <remarks>A path that is not a full path goes to the real reader, so that demo mode shows the same error.</remarks>
    public override Task<ForeignVm> LoadAsync(string hostPath, CancellationToken cancellationToken = default) =>
        File.Exists(hostPath) || !HostPath.IsFullPath(hostPath.Trim())
            ? base.LoadAsync(hostPath, cancellationToken)
            : Task.FromResult(Sample(hostPath.Trim()));

    /// <summary>
    /// Makes the sample virtual machine: a UEFI Windows Server with two disks, two adapters and some devices that are not copied.
    /// </summary>
    /// <param name="hostPath">The path that the user typed.</param>
    /// <returns>The sample.</returns>
    public static ForeignVm Sample(string hostPath)
    {
        return new ForeignVm
        {
            Name = "Web Server 2022",
            SourcePath = hostPath,
            Kind = hostPath.EndsWith(".ova", StringComparison.OrdinalIgnoreCase) ? ForeignSourceKind.Ova : ForeignSourceKind.Vmx,
            Uefi = true,
            SecureBoot = true,
            GuestOsId = "windows2019srvNext-64",
            GuestOsFamily = GuestOsFamily.Windows,
            MemoryMB = 4096,
            Processors = 2,
            Disks = new[]
            {
                new ForeignDisk("nvme0:0", new VmdkStreamSource("Web Server 2022.vmdk", () => throw new IOException("Demo mode has no disk data.")), 60L << 30, ForeignBus.Nvme, 0, 0),
                new ForeignDisk("nvme0:1", new VmdkStreamSource("Web Server 2022-data.vmdk", () => throw new IOException("Demo mode has no disk data.")), 200L << 30, ForeignBus.Nvme, 0, 1),
            },
            NetworkAdapters = new[]
            {
                new ForeignNetworkAdapter("ethernet0", "NAT", "000C29A1B2C3"),
                new ForeignNetworkAdapter("ethernet1", "VMnet2", "000C29A1B2CD"),
            },
            Notes = "IIS front end.",
            Warnings = new[]
            {
                "These devices are not copied: USB controller, sound card.",
                "The CD/DVD drive sata0:0 used \"SERVER_EVAL_x64FRE_en-us.iso\". The new virtual machine has an empty DVD drive.",
            },
        };
    }

    /// <inheritdoc />
    protected override async Task ConvertDiskAsync(DiskConversionJob job, long blockSize, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        for (int i = 1; i <= 20; i++)
        {
            await Task.Delay(_stepTime, cancellationToken);
            progress?.Report(i / 20.0);
        }
    }

    /// <inheritdoc />
    protected override Task VerifyAsync(ManifestCheck manifest, IProgress<double>? progress, CancellationToken cancellationToken) =>
        Task.Delay(_stepTime, cancellationToken);

    /// <inheritdoc />
    protected override void DeleteFile(string hostPath)
    {
        // Demo mode makes no files.
    }
}
