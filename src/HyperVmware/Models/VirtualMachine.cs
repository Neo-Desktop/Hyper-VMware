namespace HyperVmware.Models;

/// <summary>
/// A snapshot of the data for one virtual machine at one point in time.
/// The service layer makes a new instance each time it reads the host.
/// </summary>
public sealed record VirtualMachine
{
    /// <summary>The Hyper-V identifier of the virtual machine (a GUID).</summary>
    public required string Id { get; init; }

    /// <summary>The display name of the virtual machine.</summary>
    public required string Name { get; init; }

    /// <summary>The power state of the virtual machine.</summary>
    public VmState State { get; init; }

    /// <summary>The time since the virtual machine started. Zero when it is off.</summary>
    public TimeSpan Uptime { get; init; }

    /// <summary>The number of virtual processors.</summary>
    public int ProcessorCount { get; init; }

    /// <summary>The startup memory in megabytes.</summary>
    public long MemoryMB { get; init; }

    /// <summary>True when dynamic memory is on.</summary>
    public bool DynamicMemory { get; init; }

    /// <summary>The virtual machine generation (1 or 2). Zero when not known.</summary>
    public int Generation { get; init; }

    /// <summary>The configuration version, for example "10.0".</summary>
    public string ConfigurationVersion { get; init; } = string.Empty;

    /// <summary>The notes text of the virtual machine.</summary>
    public string Notes { get; init; } = string.Empty;

    /// <summary>The health text that Hyper-V gives, for example "OK".</summary>
    public string Health { get; init; } = string.Empty;

    /// <summary>The encryption and shielding level.</summary>
    public VmProtection Protection { get; init; }

    /// <summary>The Hyper-V Replica role, state and health.</summary>
    public VmReplicationStatus Replication { get; init; }
}
