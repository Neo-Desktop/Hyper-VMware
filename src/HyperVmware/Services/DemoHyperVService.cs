using HyperVmware.Models;
using HyperVmware.Services.Replication;

namespace HyperVmware.Services;

/// <summary>
/// Gives sample virtual machines. Use this service to run the UI on a computer
/// that does not have Hyper-V. Start the application with --demo to use it.
/// </summary>
/// <remarks>
/// This computer gives five sample virtual machines. Each remote host gives three sample servers with the host name in their names.
/// A remote host with a name that starts with "offline" refuses the connection, so that the error state of a host can be seen.
/// </remarks>
public sealed class DemoHyperVService : IHyperVService
{
    /// <summary>The virtual machines that the New Virtual Machine wizard made in demo mode, by GUID.</summary>
    private static readonly Dictionary<string, VirtualMachine> Added = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The power states that the demo power service set, by GUID. They replace the sample states.</summary>
    private static readonly Dictionary<string, VmState> States = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The virtual machines that the demo migration service moved, by GUID, with the key of their new host.</summary>
    private static readonly Dictionary<string, (string HostKey, VirtualMachine Machine)> Relocated = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The names that the demo rename service set, by GUID. They replace the sample names.</summary>
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The configuration versions that the demo upgrade service set, by GUID. They replace the sample versions.</summary>
    private static readonly Dictionary<string, string> Versions = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The newest configuration version of the demo host.</summary>
    public const string LatestConfigurationVersion = "12.0";

    /// <summary>The GUIDs of the virtual machines that the demo delete service removed.</summary>
    private static readonly HashSet<string> Removed = new(StringComparer.OrdinalIgnoreCase);

    private static readonly DateTime Started = DateTime.UtcNow;
    private readonly HostConnection _connection;

    /// <summary>
    /// Makes a demo service for a host.
    /// </summary>
    /// <param name="connection">The host. Null for this computer.</param>
    public DemoHyperVService(HostConnection? connection = null)
    {
        _connection = connection ?? HostConnection.Local;
    }

    /// <summary>
    /// Adds a virtual machine to the demo list, or replaces it when it is already in the list.
    /// </summary>
    /// <param name="machine">The virtual machine.</param>
    public static void AddMachine(VirtualMachine machine)
    {
        lock (Added)
        {
            Added[machine.Id] = machine;
        }

        lock (States)
        {
            Removed.Remove(machine.Id);
        }
    }

    /// <summary>
    /// Removes a virtual machine from the demo list: one that <see cref="AddMachine"/> added, or a sample.
    /// </summary>
    /// <param name="id">The GUID.</param>
    public static void RemoveMachine(string id)
    {
        lock (Added)
        {
            Added.Remove(id);
        }

        lock (States)
        {
            Removed.Add(id);
        }
    }

    /// <summary>
    /// Gives a new name to a virtual machine of the demo list, so that the next read gives the new name.
    /// </summary>
    /// <param name="id">The GUID.</param>
    /// <param name="name">The new name.</param>
    public static void RenameMachine(string id, string name)
    {
        lock (States)
        {
            Names[id] = name;
        }
    }

    /// <summary>
    /// Upgrades the configuration version of a virtual machine of the demo list to <see cref="LatestConfigurationVersion"/>,
    /// so that the next read gives the new version.
    /// </summary>
    /// <param name="id">The GUID.</param>
    public static void UpgradeMachine(string id)
    {
        lock (States)
        {
            Versions[id] = LatestConfigurationVersion;
        }
    }

    /// <summary>
    /// Sets the power state of a sample virtual machine, so that the next read gives the new state.
    /// </summary>
    /// <param name="id">The GUID.</param>
    /// <param name="state">The new power state.</param>
    public static void SetState(string id, VmState state)
    {
        lock (States)
        {
            States[id] = state;
        }
    }

    /// <summary>
    /// Moves a sample virtual machine to a different demo host, so that the next read of each host shows the move.
    /// </summary>
    /// <param name="machine">The virtual machine, as the old host gave it.</param>
    /// <param name="destinationHost">The name of the new host.</param>
    public static void Relocate(VirtualMachine machine, string destinationHost)
    {
        lock (Relocated)
        {
            Relocated[machine.Id] = (HostConnection.KeyOf(destinationHost), machine);
        }
    }

    /// <summary>
    /// Applies the moves that <see cref="Relocate"/> made: removes the virtual machines that moved away from this host,
    /// and adds the virtual machines that moved to this host.
    /// </summary>
    /// <param name="machines">The sample virtual machines of this host.</param>
    /// <returns>The virtual machines that are on this host now, sorted by name.</returns>
    private IReadOnlyList<VirtualMachine> WithRelocations(IReadOnlyList<VirtualMachine> machines)
    {
        lock (Relocated)
        {
            if (Relocated.Count == 0)
            {
                return machines;
            }

            string key = _connection.Key;
            var ids = new HashSet<string>(machines.Select(m => m.Id), StringComparer.OrdinalIgnoreCase);
            return machines
                .Where(m => !Relocated.TryGetValue(m.Id, out var moved) || moved.HostKey == key)
                .Concat(Relocated.Values.Where(r => r.HostKey == key && !ids.Contains(r.Machine.Id)).Select(r => r.Machine))
                .OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
    }

    /// <summary>
    /// Applies the changes of the demo services: the power states that <see cref="SetState"/> set,
    /// the names that <see cref="RenameMachine"/> set and the removals of <see cref="RemoveMachine"/>.
    /// A virtual machine that is not running has no uptime.
    /// </summary>
    /// <param name="machines">The sample virtual machines.</param>
    /// <returns>The virtual machines with their current states and names.</returns>
    private static IReadOnlyList<VirtualMachine> WithStates(IReadOnlyList<VirtualMachine> machines)
    {
        lock (States)
        {
            if (States.Count == 0 && Names.Count == 0 && Removed.Count == 0 && Versions.Count == 0)
            {
                return machines;
            }

            return machines
                .Where(m => !Removed.Contains(m.Id))
                .Select(m => States.TryGetValue(m.Id, out VmState state) && state != m.State
                    ? m with { State = state, Uptime = TimeSpan.Zero }
                    : m)
                .Select(m => Names.TryGetValue(m.Id, out string? name) ? m with { Name = name } : m)
                .Select(m => Versions.TryGetValue(m.Id, out string? version) ? m with { ConfigurationVersion = version } : m)
                .ToList();
        }
    }

    /// <inheritdoc />
    public string HostDisplayName => _connection.IsLocal ? "demo-host" : _connection.DisplayName;

    /// <inheritdoc />
    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        if (_connection.IsLocal)
        {
            return;
        }

        // A remote host takes some time to answer.
        await Task.Delay(300, cancellationToken);
        if (_connection.Host.Trim().StartsWith("offline", StringComparison.OrdinalIgnoreCase))
        {
            throw new HyperVServiceException($"The RPC server on {HostDisplayName} is not available. Make sure that the host is on and that the firewall allows WMI.");
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<VirtualMachine>> GetVirtualMachinesAsync(CancellationToken cancellationToken = default)
    {
        TimeSpan elapsed = DateTime.UtcNow - Started;
        if (!_connection.IsLocal)
        {
            return Task.FromResult(WithReplication(WithStates(WithRelocations(RemoteSamples(HostDisplayName, elapsed)))));
        }

        IReadOnlyList<VirtualMachine> list = new[]
        {
            Sample("Domain Controller", VmState.Running, TimeSpan.FromDays(12) + elapsed, 2, 4096, false, 2, "Windows Server 2022 domain controller.") with { Protection = VmProtection.Shielded },
            Sample("Ubuntu 24.04 Dev", VmState.Running, TimeSpan.FromHours(3) + elapsed, 4, 8192, true, 2, "Build box."),
            Sample("Windows 11 Test", VmState.Off, TimeSpan.Zero, 4, 8192, true, 2, string.Empty) with { Protection = VmProtection.Encrypted },
            Sample("Legacy XP", VmState.Saved, TimeSpan.Zero, 1, 512, false, 1, "Old line-of-business app."),
            Sample("pfSense Router", VmState.Paused, TimeSpan.Zero, 2, 2048, false, 1, string.Empty),
        };

        lock (Added)
        {
            if (Added.Count > 0)
            {
                list = list.Concat(Added.Values)
                    .OrderBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
            }
        }

        return Task.FromResult(WithReplication(WithStates(WithRelocations(list))));
    }

    /// <summary>
    /// Applies the demo replication data: the replication status of each virtual machine, and the virtual machines that
    /// demo replication made on this host (the Replica copies and the test virtual machines).
    /// </summary>
    /// <param name="machines">The virtual machines of the host.</param>
    /// <returns>The virtual machines with their replication status, and the replication virtual machines, sorted by name.</returns>
    private IReadOnlyList<VirtualMachine> WithReplication(IReadOnlyList<VirtualMachine> machines)
    {
        DemoReplicaWorld world = DemoReplicaWorld.Shared;
        string host = _connection.DisplayName;
        IReadOnlyList<VirtualMachine> made = world.MachinesOn(host);
        List<VirtualMachine> result = machines
            .Select(m => world.StatusOf(host, m.Id) is { IsEnabled: true } status ? m with { Replication = status } : m)
            .ToList();
        if (made.Count > 0)
        {
            result.AddRange(made);
            result.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
        }

        return result;
    }

    /// <summary>
    /// Gives the GUID of a sample virtual machine. The GUID comes from the name, so it stays the same while the application runs.
    /// </summary>
    /// <param name="name">The display name of the sample.</param>
    /// <returns>The GUID in upper case.</returns>
    public static string SampleId(string name)
    {
        byte[] bytes = new byte[16];
        BitConverter.GetBytes(name.GetHashCode(StringComparison.Ordinal)).CopyTo(bytes, 0);
        bytes[15] = (byte)name.Length;
        return new Guid(bytes).ToString().ToUpperInvariant();
    }

    /// <summary>
    /// Makes the sample servers of a remote demo host. The names start with the host name, so that each host has different virtual machines.
    /// </summary>
    /// <param name="host">The host display name.</param>
    /// <param name="elapsed">The time since the application started.</param>
    /// <returns>Three sample virtual machines, sorted by name.</returns>
    private static IReadOnlyList<VirtualMachine> RemoteSamples(string host, TimeSpan elapsed) => new[]
    {
        Sample($"{host} - File Server", VmState.Running, TimeSpan.FromDays(40) + elapsed, 2, 4096, false, 2, $"File shares on {host}."),
        Sample($"{host} - SQL Server", VmState.Running, TimeSpan.FromDays(7) + elapsed, 8, 32768, false, 2, "Production database."),
        Sample($"{host} - Web 01", VmState.Off, TimeSpan.Zero, 2, 2048, true, 2, string.Empty),
    };

    /// <inheritdoc />
    /// <remarks>The demo service draws a simple desktop: a colored background, two windows and a taskbar.</remarks>
    public Task<VmThumbnail?> GetThumbnailAsync(string vmId, int width, int height, CancellationToken cancellationToken = default)
    {
        // The background color comes from the identifier, so each virtual machine has a different desktop.
        int seed = vmId.GetHashCode(StringComparison.Ordinal);
        ushort background = Rgb565((byte)(0x10 + (seed & 0x3F)), (byte)(0x40 + ((seed >> 6) & 0x3F)), (byte)(0x90 + ((seed >> 12) & 0x3F)));
        ushort window = Rgb565(0xF3, 0xF3, 0xF3);
        ushort title = Rgb565(0x00, 0x79, 0xB8);
        ushort taskbar = Rgb565(0x20, 0x20, 0x20);

        byte[] data = new byte[width * height * 2];
        int taskbarTop = height - Math.Max(8, height / 16);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                ushort color = background;
                if (y >= taskbarTop)
                {
                    color = taskbar;
                }
                else if (InRect(x, y, width / 10, height / 8, width / 2, height / 2))
                {
                    color = y < height / 8 + height / 24 ? title : window;
                }
                else if (InRect(x, y, width * 5 / 12, height * 3 / 8, width / 2, height * 2 / 5))
                {
                    color = y < height * 3 / 8 + height / 24 ? title : window;
                }

                int i = (y * width + x) * 2;
                data[i] = (byte)color;
                data[i + 1] = (byte)(color >> 8);
            }
        }

        return Task.FromResult<VmThumbnail?>(new VmThumbnail(width, height, data));
    }

    /// <summary>
    /// Gives true when a point is in a rectangle.
    /// </summary>
    /// <param name="x">The point X.</param>
    /// <param name="y">The point Y.</param>
    /// <param name="left">The rectangle left edge.</param>
    /// <param name="top">The rectangle top edge.</param>
    /// <param name="w">The rectangle width.</param>
    /// <param name="h">The rectangle height.</param>
    /// <returns>True when the point is in the rectangle.</returns>
    private static bool InRect(int x, int y, int left, int top, int w, int h)
        => x >= left && x < left + w && y >= top && y < top + h;

    /// <summary>
    /// Packs an 8-bit RGB color into RGB 565.
    /// </summary>
    /// <param name="r">Red.</param>
    /// <param name="g">Green.</param>
    /// <param name="b">Blue.</param>
    /// <returns>The packed color.</returns>
    private static ushort Rgb565(byte r, byte g, byte b) => (ushort)(((r >> 3) << 11) | ((g >> 2) << 5) | (b >> 3));

    /// <summary>
    /// Makes one sample virtual machine. The identifier comes from the name, so it stays the same while the application runs.
    /// </summary>
    /// <param name="name">The display name.</param>
    /// <param name="state">The power state.</param>
    /// <param name="uptime">The time since start.</param>
    /// <param name="cpus">The number of virtual processors.</param>
    /// <param name="memoryMB">The memory in megabytes.</param>
    /// <param name="dynamic">True when dynamic memory is on.</param>
    /// <param name="generation">The generation (1 or 2).</param>
    /// <param name="notes">The notes text.</param>
    /// <returns>The sample virtual machine.</returns>
    private static VirtualMachine Sample(
        string name, VmState state, TimeSpan uptime, int cpus, long memoryMB, bool dynamic, int generation, string notes)
    {
        return new VirtualMachine
        {
            Id = SampleId(name),
            Name = name,
            State = state,
            Uptime = uptime,
            ProcessorCount = cpus,
            MemoryMB = memoryMB,
            DynamicMemory = dynamic,
            Generation = generation,
            ConfigurationVersion = "11.0",
            Notes = notes,
            Health = "OK",
        };
    }
}
