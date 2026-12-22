using HyperVmware.Conversion.Import;
using HyperVmware.Conversion.Ovf;
using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.Conversion.Export;

/// <summary>
/// Writes the files of an OVF package. <see cref="OvfFolderWriter"/> writes them in a folder.
/// <see cref="OvaFileWriter"/> writes them in one .ova file. The exporter uses only this class.
/// </summary>
/// <remarks>The order of the calls: <see cref="Begin"/>, <see cref="WriteDisk"/> for each disk, <see cref="Complete"/>.</remarks>
internal abstract class OvfPackageWriter : IDisposable
{
    /// <summary>The write buffer. Large writes are necessary for a good speed on a network share.</summary>
    protected const int BufferSize = 1024 * 1024;

    /// <summary>
    /// Makes the writer.
    /// </summary>
    /// <param name="plan">The export.</param>
    /// <param name="files">Makes the files on the host.</param>
    protected OvfPackageWriter(OvfExportPlan plan, HostFileMap files)
    {
        Plan = plan;
        Files = files;
    }

    /// <summary>The paths of the files that the writer made. The exporter deletes them after an error.</summary>
    public List<string> Made { get; } = new();

    /// <summary>The export.</summary>
    protected OvfExportPlan Plan { get; }

    /// <summary>Makes the files on the host.</summary>
    protected HostFileMap Files { get; }

    /// <summary>
    /// Makes the writer for the format of an export.
    /// </summary>
    /// <param name="plan">The export.</param>
    /// <param name="files">Makes the files on the host.</param>
    /// <returns>The writer.</returns>
    public static OvfPackageWriter Create(OvfExportPlan plan, HostFileMap files) =>
        plan.IsOva ? new OvaFileWriter(plan, files) : new OvfFolderWriter(plan, files);

    /// <summary>
    /// Starts the package.
    /// </summary>
    /// <param name="maxDescriptorSize">The maximum size of the descriptor in bytes.</param>
    /// <param name="manifestSize">The size of the manifest in bytes. 0 for no manifest.</param>
    public abstract void Begin(int maxDescriptorSize, int manifestSize);

    /// <summary>
    /// Writes one disk file.
    /// </summary>
    /// <param name="name">The name of the file in the package.</param>
    /// <param name="write">Writes the data to the stream that it gets.</param>
    public abstract void WriteDisk(string name, Action<Stream> write);

    /// <summary>
    /// Changes the descriptor to the size that the package needs. Call it before the calculation of the hash.
    /// </summary>
    /// <param name="descriptor">The descriptor.</param>
    /// <returns>The descriptor to write.</returns>
    public virtual byte[] Fit(byte[] descriptor) => descriptor;

    /// <summary>
    /// Writes the descriptor and the manifest, and completes the package.
    /// </summary>
    /// <param name="descriptor">The result of <see cref="Fit"/>.</param>
    /// <param name="manifest">The manifest. Empty for no manifest.</param>
    public abstract void Complete(byte[] descriptor, byte[] manifest);

    /// <summary>Closes the files.</summary>
    public virtual void Dispose()
    {
    }

    /// <summary>
    /// Makes a new file on the host and keeps its path in <see cref="Made"/>.
    /// </summary>
    /// <param name="hostPath">The path on the host.</param>
    /// <returns>The buffered file stream.</returns>
    protected Stream CreateFile(string hostPath)
    {
        Stream file = Files.CreateNew(hostPath);
        Made.Add(hostPath);
        return new BufferedStream(file, BufferSize);
    }
}

/// <summary>
/// Writes an OVF package as files in one folder. The descriptor is the last file, so an incomplete package has no descriptor.
/// </summary>
/// <param name="plan">The export.</param>
/// <param name="files">Makes the files on the host.</param>
internal sealed class OvfFolderWriter(OvfExportPlan plan, HostFileMap files) : OvfPackageWriter(plan, files)
{
    /// <inheritdoc />
    public override void Begin(int maxDescriptorSize, int manifestSize)
    {
    }

    /// <inheritdoc />
    public override void WriteDisk(string name, Action<Stream> write)
    {
        using Stream file = CreateFile(PathOf(name));
        write(file);
    }

    /// <inheritdoc />
    public override void Complete(byte[] descriptor, byte[] manifest)
    {
        if (manifest.Length > 0)
        {
            WriteDisk(Plan.ManifestName, s => s.Write(manifest));
        }

        WriteDisk(Plan.DescriptorName, s => s.Write(descriptor));
    }

    /// <summary>
    /// Gives the host path of a package file.
    /// </summary>
    /// <param name="name">The file name.</param>
    /// <returns>The path on the host.</returns>
    private string PathOf(string name) => HostPath.Combine(HostPath.GetFolder(Plan.TargetPath), name);
}

/// <summary>
/// Writes an OVF package as one .ova file (a tar archive): the descriptor, the manifest, then the disks.
/// </summary>
/// <remarks>
/// The descriptor must be the first file, but it has the sizes of the disk files, and they are known only after the conversion.
/// The writer thus keeps space for the descriptor and the manifest, writes the disks, then goes back and fills the space.
/// No temporary disk files are necessary. Spaces at the end of the descriptor fill the rest of its space, which XML permits.
/// </remarks>
/// <param name="plan">The export.</param>
/// <param name="files">Makes the files on the host.</param>
internal sealed class OvaFileWriter(OvfExportPlan plan, HostFileMap files) : OvfPackageWriter(plan, files)
{
    private readonly DateTimeOffset _time = DateTimeOffset.UtcNow;
    private Stream? _archive;
    private int _descriptorSize;

    /// <summary>The open archive.</summary>
    private Stream Archive => _archive ?? throw new InvalidOperationException("The package is not started.");

    /// <inheritdoc />
    public override void Begin(int maxDescriptorSize, int manifestSize)
    {
        _descriptorSize = maxDescriptorSize;
        _archive = CreateFile(Plan.TargetPath);
        WriteFile(Plan.DescriptorName, new byte[maxDescriptorSize]);
        if (manifestSize > 0)
        {
            WriteFile(Plan.ManifestName, new byte[manifestSize]);
        }
    }

    /// <inheritdoc />
    public override void WriteDisk(string name, Action<Stream> write)
    {
        long header = Archive.Position;
        Archive.Write(new byte[TarArchive.BlockSize]);
        write(Archive);

        // The size is known now. Go back and write the header.
        long end = Archive.Position;
        long size = end - header - TarArchive.BlockSize;
        Archive.Position = header;
        Archive.Write(TarArchive.CreateHeader(name, size, _time));
        Archive.Position = end;
        WritePadding(size);
    }

    /// <inheritdoc />
    public override byte[] Fit(byte[] descriptor)
    {
        byte[] result = new byte[_descriptorSize];
        Array.Fill(result, (byte)' ');
        descriptor.CopyTo(result, 0);
        return result;
    }

    /// <inheritdoc />
    public override void Complete(byte[] descriptor, byte[] manifest)
    {
        // Two empty blocks are the end of a tar archive.
        Archive.Write(new byte[2 * TarArchive.BlockSize]);
        Archive.Position = 0;
        WriteFile(Plan.DescriptorName, descriptor);
        if (manifest.Length > 0)
        {
            WriteFile(Plan.ManifestName, manifest);
        }

        Archive.Flush();
    }

    /// <inheritdoc />
    public override void Dispose() => _archive?.Dispose();

    /// <summary>
    /// Writes a small file at the current position of the archive.
    /// </summary>
    /// <param name="name">The file name.</param>
    /// <param name="data">The file data.</param>
    private void WriteFile(string name, byte[] data)
    {
        Archive.Write(TarArchive.CreateHeader(name, data.Length, _time));
        Archive.Write(data);
        WritePadding(data.Length);
    }

    /// <summary>
    /// Writes zeros up to the next tar block.
    /// </summary>
    /// <param name="size">The size of the file data before the padding.</param>
    private void WritePadding(long size) => Archive.Write(new byte[(TarArchive.BlockSize - (size % TarArchive.BlockSize)) % TarArchive.BlockSize]);
}
