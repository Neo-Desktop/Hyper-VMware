using System.IO;
using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Manage;
using HyperVmware.Models;
using HyperVmware.Models.Disks;
using HyperVmware.Services.Settings;
using HyperVmware.Services.Wmi;

namespace HyperVmware.Services.Disks;

/// <summary>
/// The disk utilities of a Hyper-V host, through WMI (namespace root\virtualization\v2).
/// <list type="bullet">
/// <item>Msvm_ImageManagementService.GetVirtualHardDiskSettingData and GetVirtualHardDiskState read the disk data.</item>
/// <item>CompactVirtualHardDisk compacts. A VHDX disk is mounted read-only during the operation, which lets the host find more unused blocks.</item>
/// <item>ConvertVirtualHardDisk makes the converted copy.</item>
/// <item>CreateVirtualHardDisk, ResizeVirtualHardDisk, MergeVirtualHardDisk and SetParentVirtualHardDisk make, resize, merge and reconnect a disk.</item>
/// <item>AttachVirtualHardDisk mounts a disk, and Msvm_MountedStorageImage.DetachVirtualHardDisk removes it.</item>
/// </list>
/// All the work runs on a background thread.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WmiVirtualDiskService : VirtualDiskServiceBase
{
    /// <summary>The Mode value of CompactVirtualHardDisk that scans for zero blocks and gives back unused blocks.</summary>
    private const ushort CompactFull = 0;

    /// <summary>The Access value of Msvm_MountedStorageImage for a read-only mount.</summary>
    private const ushort AccessReadOnly = 1;

    /// <summary>The time to wait for Windows to give drive letters to the volumes of a mounted disk.</summary>
    private static readonly TimeSpan DriveLetterWait = TimeSpan.FromSeconds(5);

    private readonly HostConnection _connection;
    private readonly object _sessionLock = new();
    private readonly Dictionary<string, IReadOnlyList<string>> _letters = new(StringComparer.OrdinalIgnoreCase);
    private WmiHostSession? _session;

    /// <summary>
    /// Makes the service for one host. The service connects when it does its first operation.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    public WmiVirtualDiskService(HostConnection connection)
    {
        _connection = connection;
    }

    /// <inheritdoc />
    protected override Task<VirtualDiskInfo> GetInfoCoreAsync(string path, CancellationToken cancellationToken) =>
        Task.Run(() => ReadInfo(Session(), path, cancellationToken), cancellationToken);

    /// <inheritdoc />
    protected override Task<bool> ExistsCoreAsync(string path, CancellationToken cancellationToken) =>
        Task.Run(
            // WMI cannot see a network path, but this computer can.
            () => _connection.IsLocal || path.StartsWith(@"\\", StringComparison.Ordinal) ? File.Exists(path) : Session().HostFileExists(path),
            cancellationToken);

    /// <inheritdoc />
    protected override Task CompactCoreAsync(VirtualDiskInfo disk, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            WmiHostSession session = Session();
            using ManagementObject images = session.GetSingleton("Msvm_ImageManagementService");

            // Optimize-VHD gives the best result for a VHDX disk when the disk is mounted read-only.
            bool mount = disk.Format == VirtualDiskFormat.Vhdx;
            if (mount)
            {
                Attach(images, disk.Path, assignDriveLetter: false, readOnly: true, "Mounting the disk read-only", progress, 0, 5, cancellationToken);
            }

            try
            {
                WmiMethodRunner.Invoke(
                    images,
                    "CompactVirtualHardDisk",
                    new Dictionary<string, object?> { ["Path"] = disk.Path, ["Mode"] = CompactFull },
                    "Compacting the disk",
                    progress,
                    mount ? 5 : 0,
                    mount ? 95 : 100,
                    cancellationToken).Dispose();
            }
            finally
            {
                if (mount)
                {
                    WmiHostSession.TryCleanup(() => Detach(session, disk.Path));
                }
            }
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task ConvertCoreAsync(
        VirtualDiskInfo disk, VirtualDiskConversion conversion, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            WmiHostSession session = Session();
            using ManagementObject images = session.GetSingleton("Msvm_ImageManagementService");
            try
            {
                WmiMethodRunner.Invoke(
                    images,
                    "ConvertVirtualHardDisk",
                    new Dictionary<string, object?>
                    {
                        ["SourcePath"] = disk.Path,
                        ["VirtualDiskSettingData"] = WmiDiskProvisioner.DiskSettings(
                            session, conversion.TargetPath, (ushort)conversion.Type, (ushort)conversion.Format, null),
                    },
                    "Converting the disk",
                    progress,
                    0,
                    100,
                    cancellationToken).Dispose();
            }
            catch
            {
                // Remove a part of the new file after an error or a stop.
                session.DeleteHostFiles(new[] { conversion.TargetPath });
                throw;
            }
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task<VirtualDiskUse> GetUseCoreAsync(string path, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            WmiHostSession session = Session();
            using ManagementObject images = session.GetSingleton("Msvm_ImageManagementService");
            return VirtualDiskUse.Find(path, WmiDiskReader.ReadReferences(session), disk =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return WmiDiskReader.TryReadParent(images, disk);
            });
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task CreateCoreAsync(VirtualDiskCreation creation, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            WmiHostSession session = Session();
            if (Path.GetDirectoryName(creation.Path) is { Length: > 0 } folder)
            {
                session.EnsureHostFolder(folder);
            }

            string settings = WmiDiskProvisioner.DiskSettings(
                session, creation.Path, (ushort)creation.Type, (ushort)VirtualDiskRules.FormatOf(creation.Path), creation.ParentPath,
                creation.ParentPath is null ? creation.SizeBytes : 0);
            try
            {
                RunImageMethod(
                    "CreateVirtualHardDisk", new() { ["VirtualDiskSettingData"] = settings }, "Making the disk", progress, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // Remove a part of the new file after a stop.
                session.DeleteHostFiles(new[] { creation.Path });
                throw;
            }
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task ResizeCoreAsync(
        VirtualDiskInfo disk, long sizeBytes, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken) =>
        Task.Run(
            () => RunImageMethod(
                "ResizeVirtualHardDisk",
                new() { ["Path"] = disk.Path, ["MaxInternalSize"] = (ulong)sizeBytes },
                "Changing the size of the disk",
                progress,
                cancellationToken),
            cancellationToken);

    /// <inheritdoc />
    protected override Task MergeCoreAsync(
        VirtualDiskInfo child, VirtualDiskInfo parent, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken) =>
        Task.Run(
            () => RunImageMethod(
                "MergeVirtualHardDisk",
                new() { ["SourcePath"] = child.Path, ["DestinationPath"] = parent.Path },
                "Merging the disk into its parent",
                progress,
                cancellationToken),
            cancellationToken);

    /// <inheritdoc />
    protected override Task ReconnectCoreAsync(string path, string parentPath, bool ignoreMismatch, CancellationToken cancellationToken) =>
        Task.Run(
            () => RunImageMethod(
                "SetParentVirtualHardDisk",
                new() { ["ChildPath"] = path, ["ParentPath"] = parentPath, ["LeafPath"] = null, ["IgnoreIDMismatch"] = ignoreMismatch },
                "Connecting the parent disk",
                null,
                cancellationToken),
            cancellationToken);

    /// <summary>
    /// Calls a method of Msvm_ImageManagementService and waits for its job.
    /// </summary>
    /// <param name="method">The method name.</param>
    /// <param name="inputs">The input parameters.</param>
    /// <param name="step">The progress text.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    private void RunImageMethod(
        string method, Dictionary<string, object?> inputs, string step, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        using ManagementObject images = Session().GetSingleton("Msvm_ImageManagementService");
        WmiMethodRunner.Invoke(images, method, inputs, step, progress, 0, 100, cancellationToken).Dispose();
    }

    /// <inheritdoc />
    protected override Task<VirtualDiskMount> MountCoreAsync(string path, bool readOnly, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            using ManagementObject images = Session().GetSingleton("Msvm_ImageManagementService");
            HashSet<string> before = _connection.IsLocal ? LocalDriveLetters() : new HashSet<string>();
            Attach(images, path, assignDriveLetter: true, readOnly, "Mounting the disk", null, 0, 100, cancellationToken);

            IReadOnlyList<string> letters = _connection.IsLocal ? WaitForNewLetters(before, cancellationToken) : Array.Empty<string>();
            lock (_letters)
            {
                _letters[path] = letters;
            }

            return new VirtualDiskMount(path, readOnly, letters);
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task UnmountCoreAsync(string path, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            if (!Detach(Session(), path))
            {
                throw new HyperVServiceException("The disk is not mounted on the host.");
            }

            lock (_letters)
            {
                _letters.Remove(path);
            }
        }, cancellationToken);

    /// <summary>
    /// Reads the settings, the state and the mount state of a disk.
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <param name="path">The disk file path.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The disk data.</returns>
    private VirtualDiskInfo ReadInfo(WmiHostSession session, string path, CancellationToken cancellationToken)
    {
        using ManagementObject images = session.GetSingleton("Msvm_ImageManagementService");
        var input = new Dictionary<string, object?> { ["Path"] = path };

        string? settings;
        using (ManagementBaseObject result = WmiMethodRunner.Invoke(
            images, "GetVirtualHardDiskSettingData", input, "Reading the disk settings", null, 0, 0, cancellationToken))
        {
            settings = result["SettingData"] as string;
        }

        string? state = null;
        string? readProblem = null;
        try
        {
            using ManagementBaseObject result = WmiMethodRunner.Invoke(
                images, "GetVirtualHardDiskState", input, "Reading the disk state", null, 0, 0, cancellationToken);
            state = result["State"] as string;
        }
        catch (HyperVServiceException ex) when ((VirtualDiskType)CimXml.ReadNumber(settings, "Type") == VirtualDiskType.Differencing)
        {
            // The parent is probably missing. The settings are sufficient to connect the parent again.
            readProblem = $"The host cannot read all the data of the disk. Examine its parent disk. {ex.Message}";
        }

        string? parent = WmiText.ReadProperty(settings is null ? null : new[] { settings }, "ParentPath").FirstOrDefault();
        bool mounted = FindMountedImage(session, path) is { } image && Dispose(image);
        IReadOnlyList<string> letters = Array.Empty<string>();
        lock (_letters)
        {
            if (mounted && _letters.TryGetValue(path, out IReadOnlyList<string>? known))
            {
                letters = known;
            }
        }

        return new VirtualDiskInfo(
            path,
            (VirtualDiskFormat)CimXml.ReadNumber(settings, "Format"),
            (VirtualDiskType)CimXml.ReadNumber(settings, "Type"),
            CimXml.ReadNumber(settings, "MaxInternalSize"),
            CimXml.ReadNumber(state, "FileSize"),
            string.IsNullOrEmpty(parent) ? null : parent)
        {
            IsMounted = mounted,
            DriveLetters = letters,
            BlockSize = CimXml.ReadNumber(settings, "BlockSize"),
            LogicalSectorSize = (int)CimXml.ReadNumber(settings, "LogicalSectorSize"),
            PhysicalSectorSize = (int)CimXml.ReadNumber(settings, "PhysicalSectorSize"),
            MinInternalSize = CimXml.ReadNumber(state, "MinInternalSize"),
            ReadProblem = readProblem,
            FragmentationPercent = state is not null && state.Contains("FragmentationPercentage", StringComparison.Ordinal)
                ? (int)CimXml.ReadNumber(state, "FragmentationPercentage")
                : null,
        };
    }

    /// <summary>
    /// Mounts a disk on the host with AttachVirtualHardDisk.
    /// </summary>
    /// <param name="images">The Msvm_ImageManagementService.</param>
    /// <param name="path">The disk file path.</param>
    /// <param name="assignDriveLetter">True to give the volumes drive letters.</param>
    /// <param name="readOnly">True to prevent changes.</param>
    /// <param name="step">The progress text.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="fromPercent">The overall percent when the step starts.</param>
    /// <param name="toPercent">The overall percent when the step is complete.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    private static void Attach(
        ManagementObject images,
        string path,
        bool assignDriveLetter,
        bool readOnly,
        string step,
        IProgress<VmTransferProgress>? progress,
        int fromPercent,
        int toPercent,
        CancellationToken cancellationToken) =>
        WmiMethodRunner.Invoke(
            images,
            "AttachVirtualHardDisk",
            new Dictionary<string, object?> { ["Path"] = path, ["AssignDriveLetter"] = assignDriveLetter, ["ReadOnly"] = readOnly },
            step,
            progress,
            fromPercent,
            toPercent,
            cancellationToken).Dispose();

    /// <summary>
    /// Removes a mounted disk from the host with Msvm_MountedStorageImage.DetachVirtualHardDisk.
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <param name="path">The disk file path.</param>
    /// <returns>True when the disk was mounted, false when it was not.</returns>
    private static bool Detach(WmiHostSession session, string path)
    {
        using ManagementObject? image = FindMountedImage(session, path);
        if (image is null)
        {
            return false;
        }

        WmiMethodRunner.Invoke(
            image, "DetachVirtualHardDisk", new Dictionary<string, object?>(), "Disconnecting the disk", null, 0, 100, CancellationToken.None).Dispose();
        return true;
    }

    /// <summary>
    /// Finds the Msvm_MountedStorageImage of a disk. Its Name property is the path of the disk file.
    /// The comparison ignores case, as Windows paths do.
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <param name="path">The disk file path.</param>
    /// <returns>The mounted image, or null when the disk is not mounted. The caller disposes it.</returns>
    private static ManagementObject? FindMountedImage(WmiHostSession session, string path)
    {
        ManagementObject? found = null;
        foreach (ManagementObject image in session.Query("SELECT * FROM Msvm_MountedStorageImage"))
        {
            if (found is null && string.Equals(image["Name"] as string, path, StringComparison.OrdinalIgnoreCase))
            {
                found = image;
            }
            else
            {
                image.Dispose();
            }
        }

        return found;
    }

    /// <summary>
    /// Disposes a WMI object in an expression.
    /// </summary>
    /// <param name="value">The object.</param>
    /// <returns>Always true.</returns>
    private static bool Dispose(ManagementObject value)
    {
        value.Dispose();
        return true;
    }

    /// <summary>
    /// Gives the drive letters of this computer, for example "C:".
    /// </summary>
    /// <returns>The drive letters.</returns>
    private static HashSet<string> LocalDriveLetters() =>
        DriveInfo.GetDrives().Select(d => d.Name.TrimEnd('\\')).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Waits until Windows gives drive letters to the volumes of a new disk on this computer.
    /// A disk without a volume that Windows can read gets no letters; the method then stops after <see cref="DriveLetterWait"/>.
    /// </summary>
    /// <param name="before">The drive letters before the mount.</param>
    /// <param name="cancellationToken">Token to stop the wait.</param>
    /// <returns>The new drive letters, sorted.</returns>
    private static IReadOnlyList<string> WaitForNewLetters(HashSet<string> before, CancellationToken cancellationToken)
    {
        DateTime end = DateTime.UtcNow + DriveLetterWait;
        while (true)
        {
            List<string> added = LocalDriveLetters().Where(l => !before.Contains(l)).Order(StringComparer.OrdinalIgnoreCase).ToList();
            if (added.Count > 0 || DateTime.UtcNow >= end)
            {
                return added;
            }

            cancellationToken.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(250));
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    /// <summary>
    /// Makes the host session one time and keeps it. The session connects when a query needs it.
    /// </summary>
    /// <returns>The host session.</returns>
    private WmiHostSession Session()
    {
        lock (_sessionLock)
        {
            return _session ??= new WmiHostSession(_connection);
        }
    }
}
