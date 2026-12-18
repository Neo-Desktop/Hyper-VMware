using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.Conversion.Import;

/// <summary>
/// Changes a path on the Hyper-V host to a path that this computer can open.
/// For the local host the path stays the same. For a remote host the path becomes the administrative share,
/// for example "\\hv01\D$\VMs\a.vmx". The tests use a subclass that maps the host paths to a temporary folder.
/// </summary>
public class HostFileMap
{
    private readonly string? _remoteHost;

    /// <summary>
    /// Makes a map.
    /// </summary>
    /// <param name="remoteHost">The name of a remote host. Null when the host is this computer.</param>
    public HostFileMap(string? remoteHost = null)
    {
        _remoteHost = remoteHost;
    }

    /// <summary>
    /// Gives the path that this computer opens for a host path.
    /// </summary>
    /// <param name="hostPath">The full path on the host.</param>
    /// <returns>The local or UNC path.</returns>
    public virtual string ToLocal(string hostPath) =>
        _remoteHost is null ? hostPath : HostPath.ToAdminShare(_remoteHost, hostPath);

    /// <summary>
    /// Tells if a file on the host exists.
    /// </summary>
    /// <param name="hostPath">The full path on the host.</param>
    /// <returns>True when the file exists.</returns>
    public bool FileExists(string hostPath) => File.Exists(ToLocal(hostPath));

    /// <summary>
    /// Opens a file on the host for reading.
    /// </summary>
    /// <param name="hostPath">The full path on the host.</param>
    /// <returns>A readable, seekable stream.</returns>
    public Stream OpenRead(string hostPath) =>
        new FileStream(ToLocal(hostPath), FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, FileOptions.RandomAccess);

    /// <summary>
    /// Makes a new file on the host. The method makes the missing folders. It does not replace a file.
    /// </summary>
    /// <param name="hostPath">The full path on the host.</param>
    /// <returns>A writable, seekable stream.</returns>
    /// <exception cref="IOException">The file exists.</exception>
    public Stream CreateNew(string hostPath)
    {
        string local = ToLocal(hostPath);
        Directory.CreateDirectory(Path.GetDirectoryName(local)!);
        return new FileStream(local, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, bufferSize: 4096, FileOptions.RandomAccess);
    }

    /// <summary>
    /// Deletes a file on the host when it exists.
    /// </summary>
    /// <param name="hostPath">The full path on the host.</param>
    public void Delete(string hostPath) => File.Delete(ToLocal(hostPath));
}
