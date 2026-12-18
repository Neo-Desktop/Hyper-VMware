using DiscUtils;
using DiscUtils.Streams;
using HyperVmware.Conversion.Import;

namespace HyperVmware.Conversion.Tests;

/// <summary>
/// A temporary folder that acts as drive D: of a Hyper-V host. Host paths such as "D:\VMs\a.vmx" map to files in the folder,
/// so that the tests use the same host paths as the application, also on Linux.
/// </summary>
internal sealed class TestHost : HostFileMap, IDisposable
{
    /// <summary>Makes a new empty folder.</summary>
    public TestHost()
    {
        Root = Path.Combine(Path.GetTempPath(), "hvm-conv-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    /// <summary>The temporary folder.</summary>
    public string Root { get; }

    /// <inheritdoc />
    public override string ToLocal(string hostPath)
    {
        Assert.StartsWith(@"D:\", hostPath, StringComparison.OrdinalIgnoreCase);
        return Path.Combine(new[] { Root }.Concat(hostPath[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries)).ToArray());
    }

    /// <summary>
    /// Writes a text file at a host path.
    /// </summary>
    /// <param name="hostPath">The host path.</param>
    /// <param name="text">The text.</param>
    public void WriteText(string hostPath, string text)
    {
        string local = ToLocal(hostPath);
        Directory.CreateDirectory(Path.GetDirectoryName(local)!);
        File.WriteAllText(local, text);
    }

    /// <summary>
    /// Makes a VMDK disk at a host path and writes data at offsets.
    /// </summary>
    /// <param name="hostPath">The host path.</param>
    /// <param name="capacity">The disk size in bytes.</param>
    /// <param name="type">The VMDK type.</param>
    /// <param name="writes">The data to write, by disk offset.</param>
    /// <param name="adapter">The adapter type in the descriptor.</param>
    public void MakeVmdk(string hostPath, long capacity, DiscUtils.Vmdk.DiskCreateType type, IEnumerable<(long Offset, byte[] Data)>? writes = null, DiscUtils.Vmdk.DiskAdapterType adapter = DiscUtils.Vmdk.DiskAdapterType.LsiLogicScsi)
    {
        string local = ToLocal(hostPath);
        Directory.CreateDirectory(Path.GetDirectoryName(local)!);
        using DiscUtils.Vmdk.Disk disk = DiscUtils.Vmdk.Disk.Initialize(local, capacity, type, adapter);
        Write(disk, writes);
    }

    /// <summary>
    /// Writes data into a disk.
    /// </summary>
    /// <param name="disk">The disk.</param>
    /// <param name="writes">The data to write, by disk offset. Can be null.</param>
    public static void Write(VirtualDisk disk, IEnumerable<(long Offset, byte[] Data)>? writes)
    {
        foreach ((long offset, byte[] data) in writes ?? Enumerable.Empty<(long, byte[])>())
        {
            disk.Content.Position = offset;
            disk.Content.Write(data, 0, data.Length);
        }
    }

    /// <summary>
    /// Reads all data of a disk.
    /// </summary>
    /// <param name="disk">The disk.</param>
    /// <returns>The data.</returns>
    public static byte[] ReadAll(VirtualDisk disk) => ReadAll(disk.Content);

    /// <summary>
    /// Reads all data of a stream from its start.
    /// </summary>
    /// <param name="content">The stream.</param>
    /// <returns>The data.</returns>
    public static byte[] ReadAll(Stream content)
    {
        using var memory = new MemoryStream();
        content.Position = 0;
        content.CopyTo(memory);
        return memory.ToArray();
    }

    /// <summary>
    /// Opens a VHDX file at a host path.
    /// </summary>
    /// <param name="hostPath">The host path.</param>
    /// <returns>The disk.</returns>
    public DiscUtils.Vhdx.Disk OpenVhdx(string hostPath) =>
        new(File.OpenRead(ToLocal(hostPath)), Ownership.Dispose);

    /// <summary>
    /// Makes a block of test data.
    /// </summary>
    /// <param name="length">The length.</param>
    /// <param name="seed">The value of the first byte.</param>
    /// <returns>The data.</returns>
    public static byte[] Pattern(int length, int seed) => Enumerable.Range(0, length).Select(i => (byte)((i * 7) + seed)).ToArray();

    /// <summary>Deletes the folder.</summary>
    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // A file can still be open on Windows. The temporary folder is cleaned later.
        }
    }
}
