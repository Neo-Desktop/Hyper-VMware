using System.IO;
using HyperVmware.Sharing;

namespace HyperVmware.Services;

/// <summary>
/// The guest file copy service for the demo mode (--demo). It copies the files to a folder on this
/// computer: %TEMP%\Hyper-VMware-Demo\&lt;VM GUID&gt;, with the guest path below it.
/// </summary>
public sealed class DemoGuestFileCopyService : GuestFileCopyServiceBase
{
    /// <summary>The folder that acts as the disks of the demo guests.</summary>
    public static string DemoRoot { get; } = Path.Combine(Path.GetTempPath(), "Hyper-VMware-Demo");

    /// <inheritdoc />
    protected override bool EnsureGuestServices(string vmId) => false;

    /// <inheritdoc />
    protected override void CopyOne(string vmId, FileCopyItem item)
    {
        string relative = item.GuestPath.Replace(":", string.Empty, StringComparison.Ordinal).TrimStart('\\', '/');
        string target = Path.Combine(DemoRoot, vmId, relative.Replace('\\', Path.DirectorySeparatorChar));
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(item.SourcePath, target, overwrite: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new HyperVServiceException(ex.Message, ex);
        }
    }

    /// <inheritdoc />
    protected override string? ReadGuestOsName(string vmId) => "Windows 11 Pro (demo)";
}
