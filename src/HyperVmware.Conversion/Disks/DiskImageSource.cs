using DiscUtils;
using DiscUtils.Streams;
using HyperVmware.Conversion.Model;
using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.Conversion.Disks;

/// <summary>
/// An open source disk: the content as the guest sees it, and its size. Disposing it closes all files of the disk.
/// </summary>
public sealed class DiskImage : IDisposable
{
    private readonly IReadOnlyList<IDisposable> _owned;

    /// <summary>
    /// Makes the disk.
    /// </summary>
    /// <param name="content">The content. The disk disposes it.</param>
    /// <param name="capacity">The size in bytes.</param>
    /// <param name="owned">More objects to dispose with the disk, for example the layer files.</param>
    public DiskImage(SparseStream content, long capacity, IReadOnlyList<IDisposable>? owned = null)
    {
        Content = content;
        Capacity = capacity;
        _owned = owned ?? Array.Empty<IDisposable>();
    }

    /// <summary>The content. Its extents are the parts that have data.</summary>
    public SparseStream Content { get; }

    /// <summary>The size of the disk as the guest sees it, in bytes.</summary>
    public long Capacity { get; }

    /// <summary>Closes the content and the files.</summary>
    public void Dispose()
    {
        Content.Dispose();
        foreach (IDisposable item in _owned)
        {
            item.Dispose();
        }
    }
}

/// <summary>
/// Tells where to read the data of one source disk. A subclass opens a VMDK file with its snapshot chain,
/// or a VMDK entry in an OVA package.
/// </summary>
public abstract class DiskImageSource
{
    /// <summary>The text that names the disk in progress and error texts, for example "web01.vmdk".</summary>
    public abstract string DisplayName { get; }

    /// <summary>
    /// Opens the disk for reading.
    /// </summary>
    /// <returns>The disk. The caller disposes it.</returns>
    /// <exception cref="ConversionException">The disk cannot be opened.</exception>
    public DiskImage Open()
    {
        try
        {
            return OpenCore();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException
            or InvalidOperationException or ArgumentException or NullReferenceException)
        {
            // DiscUtils gives a NullReferenceException for some damaged descriptors.
            throw new ConversionException($"Cannot open the disk \"{DisplayName}\": {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Opens the disk for reading. <see cref="Open"/> changes the usual errors to <see cref="ConversionException"/>.
    /// </summary>
    /// <returns>The disk.</returns>
    protected abstract DiskImage OpenCore();

    /// <summary>
    /// Opens the content of a chain of layers. The first layer is the newest (the current state); the last layer has no parent.
    /// </summary>
    /// <param name="layers">The layers, newest first.</param>
    /// <returns>The disk. It disposes the layers.</returns>
    protected static DiskImage Stack(IReadOnlyList<VirtualDiskLayer> layers)
    {
        SparseStream? content = null;
        for (int i = layers.Count - 1; i >= 0; i--)
        {
            content = layers[i].OpenContent(content!, Ownership.Dispose);
        }

        return new DiskImage(content!, layers[0].Capacity, layers);
    }
}

/// <summary>
/// A disk in a file on the host that can have a chain of parent disks (a snapshot chain). The class opens each layer and
/// follows the parent links, so the result is the current state. A subclass opens one layer of its format and finds its parent.
/// </summary>
public abstract class ChainedFileSource : DiskImageSource
{
    /// <summary>The maximum number of layers. A larger chain is a loop or a damaged file.</summary>
    public const int MaxChainLength = 255;

    /// <summary>
    /// Makes the source.
    /// </summary>
    /// <param name="hostPath">The path on the host.</param>
    /// <param name="toLocal">Changes a host path to a path that this computer can open, see <see cref="Import.HostFileMap.ToLocal"/>.</param>
    protected ChainedFileSource(string hostPath, Func<string, string> toLocal)
    {
        HostPath = hostPath;
        ToLocal = toLocal;
    }

    /// <summary>The path on the host.</summary>
    public string HostPath { get; }

    /// <inheritdoc />
    public override string DisplayName => EasyInstall.Provisioning.HostPath.GetFileName(HostPath);

    /// <summary>Changes a host path to a path that this computer can open.</summary>
    protected Func<string, string> ToLocal { get; }

    /// <inheritdoc />
    protected override DiskImage OpenCore()
    {
        var layers = new List<VirtualDiskLayer>();
        var paths = new List<string>();
        try
        {
            string path = HostPath;
            while (true)
            {
                if (layers.Count >= MaxChainLength || paths.Contains(path, StringComparer.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("The snapshot chain of the disk is a loop or is too long.");
                }

                VirtualDiskLayer layer = OpenLayer(path);
                layers.Add(layer);
                paths.Add(path);
                if (layers.Count > 1)
                {
                    CheckLink(layers[^2], layer, path);
                }

                if (!layer.NeedsParent)
                {
                    break;
                }

                path = FindParent(path, layer);
            }

            return Stack(layers);
        }
        catch
        {
            foreach (VirtualDiskLayer layer in layers)
            {
                layer.Dispose();
            }

            throw;
        }
    }

    /// <summary>
    /// Opens one file of the chain for reading.
    /// </summary>
    /// <param name="hostPath">The path on the host.</param>
    /// <returns>The layer.</returns>
    protected abstract VirtualDiskLayer OpenLayer(string hostPath);

    /// <summary>
    /// Gives the host path of the parent of a layer.
    /// </summary>
    /// <param name="childPath">The host path of the layer.</param>
    /// <param name="child">The layer. It needs a parent.</param>
    /// <returns>The host path of the parent.</returns>
    /// <exception cref="InvalidDataException">The layer does not name a parent that is on the host.</exception>
    protected abstract string FindParent(string childPath, VirtualDiskLayer child);

    /// <summary>
    /// Makes sure that a parent is the disk that its child was made from. The base method accepts each parent.
    /// </summary>
    /// <param name="child">The child layer.</param>
    /// <param name="parent">The parent layer.</param>
    /// <param name="parentPath">The host path of the parent, for the error text.</param>
    /// <exception cref="InvalidDataException">The parent is not the correct disk.</exception>
    protected virtual void CheckLink(VirtualDiskLayer child, VirtualDiskLayer parent, string parentPath)
    {
    }

    /// <summary>
    /// Makes the error for a layer that does not name its parent.
    /// </summary>
    /// <param name="childPath">The host path of the layer.</param>
    /// <returns>The exception.</returns>
    protected static InvalidDataException NoParent(string childPath) =>
        new($"The snapshot disk \"{EasyInstall.Provisioning.HostPath.GetFileName(childPath)}\" does not name its parent disk.");
}

/// <summary>
/// A VMDK disk in a file. The descriptor can point to more extent files (split disks, "-flat" files)
/// and to a parent disk (a snapshot chain).
/// </summary>
/// <remarks>
/// DiscUtils.Vmdk.Disk cannot open a chain (version 1.0.93 gives a NullReferenceException), so the base class opens each layer.
/// </remarks>
public sealed class VmdkFileSource : ChainedFileSource
{
    /// <summary>
    /// Makes the source.
    /// </summary>
    /// <param name="hostPath">The path on the host.</param>
    /// <param name="toLocal">Changes a host path to a path that this computer can open, see <see cref="Import.HostFileMap.ToLocal"/>.</param>
    public VmdkFileSource(string hostPath, Func<string, string> toLocal)
        : base(hostPath, toLocal)
    {
    }

    /// <inheritdoc />
    protected override VirtualDiskLayer OpenLayer(string hostPath) => new DiscUtils.Vmdk.DiskImageFile(ToLocal(hostPath), FileAccess.Read, false);

    /// <inheritdoc />
    protected override string FindParent(string childPath, VirtualDiskLayer child) =>
        ResolveParent(childPath, child.GetParentLocations().FirstOrDefault() ?? throw NoParent(childPath));

    /// <summary>
    /// Gives the host path of a parent disk. A relative hint is in the folder of the child. An ESXi path (/vmfs/volumes/...)
    /// or a path of a different computer is not on the host, so the method uses its file name in the folder of the child.
    /// </summary>
    /// <param name="childPath">The host path of the child disk.</param>
    /// <param name="hint">The parentFileNameHint of the child.</param>
    /// <returns>The host path of the parent.</returns>
    internal static string ResolveParent(string childPath, string hint)
    {
        string folder = EasyInstall.Provisioning.HostPath.GetFolder(childPath);
        if (EasyInstall.Provisioning.HostPath.IsFullPath(hint) || hint.StartsWith('/'))
        {
            return EasyInstall.Provisioning.HostPath.Combine(folder, EasyInstall.Provisioning.HostPath.GetFileName(hint));
        }

        return EasyInstall.Provisioning.HostPath.Combine(folder, hint);
    }
}

/// <summary>
/// A VMDK disk in a part of a larger file, for example a stream-optimized disk in an OVA package.
/// The disk must be one file (monolithic sparse or stream-optimized) without a parent.
/// </summary>
public sealed class VmdkStreamSource : DiskImageSource
{
    private readonly Func<Stream> _open;

    /// <summary>
    /// Makes the source.
    /// </summary>
    /// <param name="displayName">The name of the disk, for example the entry name in the package.</param>
    /// <param name="open">Opens a new seekable stream of the disk data. The disk disposes the stream.</param>
    public VmdkStreamSource(string displayName, Func<Stream> open)
    {
        DisplayName = displayName;
        _open = open;
    }

    /// <inheritdoc />
    public override string DisplayName { get; }

    /// <inheritdoc />
    protected override DiskImage OpenCore()
    {
        var layer = new DiscUtils.Vmdk.DiskImageFile(_open(), Ownership.Dispose);
        if (layer.NeedsParent)
        {
            layer.Dispose();
            throw new InvalidDataException("The disk is a snapshot disk without its parent. A package must have complete disks.");
        }

        return Stack(new[] { layer });
    }
}
