using System.Collections.Concurrent;
using System.IO;
using HyperVmware.Sharing;
using HyperVmware.Sharing.Protocol;

namespace HyperVmware.Services;

/// <summary>
/// The application side of the guest agent protocol: it gives the sessions the virtual machine names,
/// the settings and the shared folder grants, and it tells the user interface about agents and received files.
/// </summary>
/// <remarks>
/// The sessions run on background threads. The events of this class come on the thread of the
/// <see cref="SynchronizationContext"/> that was current when the broker was made, normally the user interface thread.
/// </remarks>
public sealed class GuestAgentBroker : IGuestBroker
{
    /// <summary>The default largest file from a guest: 64 GiB.</summary>
    public const long DefaultMaxReceiveBytes = 64L * 1024 * 1024 * 1024;

    private readonly ConcurrentDictionary<Guid, string> _vmNames = new();
    private readonly ConcurrentDictionary<Guid, GuestAgentInfo> _agents = new();
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private ISharedFoldersService? _sharedFolders;

    /// <summary>The root folder for received files: Downloads\Hyper-VMware in the profile of the user.</summary>
    public static string ReceiveRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "Hyper-VMware");

    /// <summary>Occurs when a guest agent says hello. The argument is the virtual machine GUID.</summary>
    public event EventHandler<Guid>? AgentChanged;

    /// <summary>Occurs when a file came from a guest.</summary>
    public event EventHandler<ReceivedFileEventArgs>? FileReceived;

    /// <inheritdoc />
    public long MaxReceiveBytes { get; set; } = DefaultMaxReceiveBytes;

    /// <summary>
    /// Sets the shared folders service of the connected host. Null when no host is connected.
    /// </summary>
    /// <param name="service">The service.</param>
    public void SetSharedFolders(ISharedFoldersService? service) => _sharedFolders = service;

    /// <summary>
    /// Replaces the list of known virtual machines. Connections from other partitions are refused.
    /// </summary>
    /// <param name="vms">The GUID and name of each virtual machine.</param>
    public void SetVirtualMachines(IEnumerable<(Guid Id, string Name)> vms)
    {
        var current = vms.ToDictionary(v => v.Id, v => v.Name);
        foreach (Guid id in _vmNames.Keys.Where(k => !current.ContainsKey(k)))
        {
            _vmNames.TryRemove(id, out _);
        }

        foreach (var (id, name) in current)
        {
            _vmNames[id] = name;
        }
    }

    /// <summary>
    /// Gives the data of the agent of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The agent data, or null when no agent connected since the application started.</returns>
    public GuestAgentInfo? GetAgent(Guid vmId) => _agents.GetValueOrDefault(vmId);

    /// <summary>
    /// Gives the folder for the files of one virtual machine: the receive root and the virtual machine name.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The full folder path.</returns>
    public string GetReceiveFolder(Guid vmId)
    {
        string name = _vmNames.GetValueOrDefault(vmId) ?? vmId.ToString();
        try
        {
            return Path.Combine(ReceiveRoot, ReceivedFileWriter.SanitizePath(name.Replace('/', '_').Replace('\\', '_'))[0]);
        }
        catch (InvalidDataException)
        {
            // A name such as ".." is not a folder name. Use the GUID.
            return Path.Combine(ReceiveRoot, vmId.ToString());
        }
    }

    /// <inheritdoc />
    public string? GetVmName(Guid vmId) => _vmNames.GetValueOrDefault(vmId);

    /// <inheritdoc />
    public VmSharingSettings GetSettings(Guid vmId) => _sharedFolders?.GetSettings(vmId) ?? VmSharingSettings.Default;

    /// <inheritdoc />
    public ShareGrant GetShareGrant(Guid vmId) => _sharedFolders?.GetShareGrant(vmId) ?? ShareGrant.None;

    /// <inheritdoc />
    public void OnAgentHello(Guid vmId, GuestAgentInfo info)
    {
        _agents[vmId] = info;
        Post(() => AgentChanged?.Invoke(this, vmId));
    }

    /// <inheritdoc />
    public void OnFileReceived(Guid vmId, string hostPath, long size)
    {
        var args = new ReceivedFileEventArgs(vmId, hostPath, size);
        Post(() => FileReceived?.Invoke(this, args));
    }

    /// <summary>Runs an action on the thread of the broker's synchronization context.</summary>
    /// <param name="action">The action.</param>
    private void Post(Action action)
    {
        if (_context is null)
        {
            action();
        }
        else
        {
            _context.Post(_ => action(), null);
        }
    }
}

/// <summary>
/// The data of a file that came from a guest.
/// </summary>
/// <param name="VmId">The virtual machine GUID.</param>
/// <param name="HostPath">The path of the file on the host.</param>
/// <param name="Size">The file size in bytes.</param>
public sealed record ReceivedFileEventArgs(Guid VmId, string HostPath, long Size);
