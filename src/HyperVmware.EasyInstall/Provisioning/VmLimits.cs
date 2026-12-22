namespace HyperVmware.EasyInstall.Provisioning;

/// <summary>
/// The Windows version and the processors of a Hyper-V host.
/// </summary>
/// <param name="Build">The Windows build number, for example 26100 for Windows Server 2025. Zero when it is not known.</param>
/// <param name="LogicalProcessors">The number of logical processors. Zero when it is not known.</param>
public sealed record HostPlatform(int Build, int LogicalProcessors)
{
    /// <summary>A host that did not give its values.</summary>
    public static HostPlatform Unknown { get; } = new(0, 0);

    /// <summary>
    /// Gives the most virtual processors for a new virtual machine: the limit of the generation, or the logical processors of the host
    /// when there are fewer. Hyper-V does not start a virtual machine with more virtual processors than the host has.
    /// </summary>
    /// <param name="generation">The generation: 1 or 2.</param>
    /// <returns>The number of processors, 1 or more.</returns>
    public int MaxProcessorsFor(int generation)
    {
        int limit = VmLimits.For(generation, Build).MaxProcessors;
        return LogicalProcessors > 0 ? Math.Min(LogicalProcessors, limit) : limit;
    }
}

/// <summary>
/// The largest virtual machine that Hyper-V can make. The New Virtual Machine wizard and the settings dialog use the same limits.
/// The values are from the Microsoft page "Maximum scale limits for Hyper-V in Windows Server".
/// </summary>
/// <param name="MaxProcessors">The most virtual processors.</param>
/// <param name="MaxMemoryMB">The most memory in megabytes.</param>
public sealed record VmLimits(int MaxProcessors, long MaxMemoryMB)
{
    /// <summary>The smallest memory size that Hyper-V accepts, in megabytes.</summary>
    public const long MinMemoryMB = 32;

    private const long MBPerTB = 1024L * 1024;

    /// <summary>The limits of generation 1. They are the same on all hosts.</summary>
    public static VmLimits Generation1 { get; } = new(64, MBPerTB);

    /// <summary>The generation 2 limits, newest host first. Each item has the first Windows build that has the limits.</summary>
    private static readonly (int FirstBuild, VmLimits Limits)[] Generation2 =
    {
        (26100, new VmLimits(2048, 240 * MBPerTB)), // Windows Server 2025.
        (20348, new VmLimits(1024, 240 * MBPerTB)), // Windows Server 2022.
        (14393, new VmLimits(240, 12 * MBPerTB)),   // Windows Server 2016 and 2019.
        (0, new VmLimits(64, MBPerTB)),             // Windows Server 2012 R2.
    };

    /// <summary>
    /// Gives the limits for a generation on a host.
    /// </summary>
    /// <param name="generation">The generation: 1 or 2.</param>
    /// <param name="hostBuild">
    /// The Windows build number of the host. When it is zero (not known), the method gives the newest limits,
    /// and the host refuses a value that it does not support.
    /// </param>
    /// <returns>The limits.</returns>
    public static VmLimits For(int generation, int hostBuild) =>
        generation == 1 ? Generation1
        : hostBuild <= 0 ? Generation2[0].Limits
        : Generation2.First(g => hostBuild >= g.FirstBuild).Limits;
}
