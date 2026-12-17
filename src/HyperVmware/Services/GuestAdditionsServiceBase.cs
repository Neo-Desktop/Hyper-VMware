using System.IO;
using HyperVmware.GuestAdditions;

namespace HyperVmware.Services;

/// <summary>
/// The shared part of the Guest Additions services. It makes the image and runs the steps
/// on a background thread. Subclasses copy the image to the host and change the DVD drive.
/// </summary>
public abstract class GuestAdditionsServiceBase : IGuestAdditionsService
{
    /// <summary>The start of the file name of each Guest Additions image.</summary>
    private const string ImagePrefix = "HyperVmware-GuestAdditions-";

    /// <summary>The image that the service inserts.</summary>
    protected static GuestAdditionsImage Image => GuestAdditionsImage.Default;

    /// <summary>The folder on this computer that keeps the images: %LOCALAPPDATA%\Hyper-VMware\GuestAdditions.</summary>
    protected static string LocalCacheDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hyper-VMware", "GuestAdditions");

    /// <summary>
    /// Gives true when a path is a Hyper-VMware Guest Additions image of any version.
    /// </summary>
    /// <param name="path">The host path of an image, or null.</param>
    /// <returns>True for a Guest Additions image.</returns>
    public static bool IsGuestAdditionsMedia(string? path) =>
        !string.IsNullOrEmpty(path)
        && Path.GetFileName(path).StartsWith(ImagePrefix, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public Task<string?> GetInsertedMediaAsync(string vmId, CancellationToken cancellationToken = default)
    {
        string id = NormalizeId(vmId);
        return Task.Run(() => ReadInsertedMedia(id), cancellationToken);
    }

    /// <inheritdoc />
    public Task<GuestAdditionsResult> InsertAsync(string vmId, CancellationToken cancellationToken = default)
    {
        string id = NormalizeId(vmId);
        return Task.Run(() =>
        {
            string hostPath = StageImage();
            cancellationToken.ThrowIfCancellationRequested();
            bool driveAdded = InsertDisc(id, hostPath);
            return new GuestAdditionsResult(hostPath, driveAdded);
        }, cancellationToken);
    }

    /// <summary>
    /// Makes sure that the image is on the host.
    /// </summary>
    /// <returns>The path of the image on the host.</returns>
    /// <exception cref="HyperVServiceException">The image cannot be written or copied.</exception>
    protected abstract string StageImage();

    /// <summary>
    /// Puts an image into a DVD drive of the virtual machine. Adds a DVD drive when there is none.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID, in uppercase.</param>
    /// <param name="hostIsoPath">The path of the image on the host.</param>
    /// <returns>True when the method added a DVD drive.</returns>
    /// <exception cref="HyperVServiceException">The operation failed.</exception>
    protected abstract bool InsertDisc(string vmId, string hostIsoPath);

    /// <summary>
    /// Reads the path of the image in a DVD drive of the virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID, in uppercase.</param>
    /// <returns>The host path, or null when no DVD drive has a disc.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    protected abstract string? ReadInsertedMedia(string vmId);

    /// <summary>
    /// Writes the image to a folder, and changes file system errors to <see cref="HyperVServiceException"/>.
    /// </summary>
    /// <param name="directory">The folder for the image.</param>
    /// <returns>The full path of the image.</returns>
    /// <exception cref="HyperVServiceException">The image cannot be written.</exception>
    protected static string BuildImage(string directory)
    {
        try
        {
            return Image.EnsureBuilt(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new HyperVServiceException($"Cannot write the Guest Additions image to {directory}: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Checks a virtual machine identifier. The identifier goes into WQL queries, so only a GUID is accepted.
    /// </summary>
    /// <param name="vmId">The identifier.</param>
    /// <returns>The GUID in uppercase, the form that Hyper-V uses.</returns>
    /// <exception cref="HyperVServiceException">The identifier is not a GUID.</exception>
    private static string NormalizeId(string vmId) =>
        Guid.TryParse(vmId, out Guid guid)
            ? guid.ToString().ToUpperInvariant()
            : throw new HyperVServiceException($"\"{vmId}\" is not a virtual machine identifier.");
}
