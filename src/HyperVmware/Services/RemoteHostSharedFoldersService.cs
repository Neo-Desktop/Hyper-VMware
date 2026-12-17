using System.IO;
using HyperVmware.Sharing;

namespace HyperVmware.Services;

/// <summary>
/// The shared folders service for a remote Hyper-V host. It keeps the drag and drop settings, but
/// it refuses shared folders: the guest agents connect to the host over Hyper-V sockets, and those
/// connections reach only an application that runs on the host itself.
/// </summary>
public sealed class RemoteHostSharedFoldersService : SharedFoldersServiceBase
{
    /// <summary>
    /// Makes the service for one remote host.
    /// </summary>
    /// <param name="hostName">The host name. Each host has its own settings file.</param>
    public RemoteHostSharedFoldersService(string hostName)
        : base(new SharingSettingsStore(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hyper-VMware"), hostName))
    {
        HostComputerName = hostName;
    }

    /// <inheritdoc />
    public override string? UnsupportedReason =>
        "Shared folders and copy from the guest work only when Hyper-VMware runs on the Hyper-V host. Drag and drop to the guest works on remote hosts too.";

    /// <inheritdoc />
    protected override string HostComputerName { get; }

    /// <inheritdoc />
    protected override bool IsProvisioned(Guid vmId, IReadOnlyList<SharedFolder> active) => active.Count == 0;

    /// <inheritdoc />
    protected override Task ProvisionAsync(Guid vmId, IReadOnlyList<SharedFolder> active, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    /// <inheritdoc />
    protected override string? GetPassword(Guid vmId) => null;

    /// <inheritdoc />
    protected override IReadOnlyList<string> GetHostAddresses() => Array.Empty<string>();
}
