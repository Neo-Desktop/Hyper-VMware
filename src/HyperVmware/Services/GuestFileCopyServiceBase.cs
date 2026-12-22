using HyperVmware.Sharing;

namespace HyperVmware.Services;

/// <summary>
/// The shared part of the guest file copy services: the background thread, the progress, the
/// cancellation and the failure list. Subclasses copy one file and enable the integration service.
/// </summary>
public abstract class GuestFileCopyServiceBase : IGuestFileCopyService
{
    /// <inheritdoc />
    public Task<string?> GetGuestOsNameAsync(string vmId, CancellationToken cancellationToken = default)
    {
        string id = VmIds.Normalize(vmId);
        return Task.Run(() => ReadGuestOsName(id), cancellationToken);
    }

    /// <inheritdoc />
    public Task<GuestCopyResult> CopyToGuestAsync(
        string vmId,
        IReadOnlyList<FileCopyItem> items,
        IProgress<GuestCopyProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        string id = VmIds.Normalize(vmId);
        return Task.Run(() =>
        {
            bool enabled = EnsureGuestServices(id);
            long total = items.Sum(i => i.Size);
            long done = 0;
            int copied = 0;
            var failures = new List<string>();

            for (int i = 0; i < items.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                FileCopyItem item = items[i];
                progress?.Report(new GuestCopyProgress(i, items.Count, item.GuestPath, done, total));
                try
                {
                    CopyOne(id, item);
                    copied++;
                }
                catch (HyperVServiceException ex)
                {
                    failures.Add($"{item.SourcePath}: {ex.Message}");
                }

                done += item.Size;
            }

            return new GuestCopyResult(copied, failures, enabled);
        }, cancellationToken);
    }

    /// <summary>
    /// Makes sure that the Guest Service Interface integration service is on.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID, in uppercase.</param>
    /// <returns>True when the method turned the service on.</returns>
    /// <exception cref="HyperVServiceException">The service cannot be turned on.</exception>
    protected abstract bool EnsureGuestServices(string vmId);

    /// <summary>
    /// Copies one file into the guest. The guest folders are made when necessary.
    /// An existing guest file is replaced only when <see cref="FileCopyItem.Overwrite"/> is true.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID, in uppercase.</param>
    /// <param name="item">The file.</param>
    /// <exception cref="HyperVServiceException">The copy failed.</exception>
    protected abstract void CopyOne(string vmId, FileCopyItem item);

    /// <summary>
    /// Reads the guest operating system name.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID, in uppercase.</param>
    /// <returns>The name, or null.</returns>
    protected abstract string? ReadGuestOsName(string vmId);
}
