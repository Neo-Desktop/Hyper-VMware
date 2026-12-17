using HyperVmware.Sharing;

namespace HyperVmware.Services;

/// <summary>
/// Copies files from the host into a running virtual machine, like Copy-VMFile.
/// Hyper-V does this through the Guest Service Interface integration service, so the guest
/// does not need a network or the Hyper-VMware agent.
/// </summary>
public interface IGuestFileCopyService
{
    /// <summary>
    /// Reads the guest operating system name from the data exchange (KVP) integration service.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The name, for example "Windows 10 Pro", or null when the guest did not give it.</returns>
    Task<string?> GetGuestOsNameAsync(string vmId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Copies files into the guest. The service enables the Guest Service Interface when it is off.
    /// A file that fails does not stop the other files.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="items">The files and their guest paths.</param>
    /// <param name="progress">Gets a report before each file. Can be null.</param>
    /// <param name="cancellationToken">Token to stop after the current file.</param>
    /// <returns>The result.</returns>
    /// <exception cref="HyperVServiceException">The copy cannot start, for example because the virtual machine is off.</exception>
    Task<GuestCopyResult> CopyToGuestAsync(
        string vmId,
        IReadOnlyList<FileCopyItem> items,
        IProgress<GuestCopyProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// The progress of a copy to the guest.
/// </summary>
/// <param name="Index">The number of the current file, from 0.</param>
/// <param name="Count">The number of files.</param>
/// <param name="CurrentFile">The guest path of the current file.</param>
/// <param name="BytesDone">The bytes of the files that are done.</param>
/// <param name="BytesTotal">The bytes of all files.</param>
public sealed record GuestCopyProgress(int Index, int Count, string CurrentFile, long BytesDone, long BytesTotal);

/// <summary>
/// The result of a copy to the guest.
/// </summary>
/// <param name="Copied">The number of files that were copied.</param>
/// <param name="Failures">One text for each file that failed.</param>
/// <param name="EnabledGuestServices">True when the service enabled the Guest Service Interface for this copy.</param>
public sealed record GuestCopyResult(int Copied, IReadOnlyList<string> Failures, bool EnabledGuestServices);
