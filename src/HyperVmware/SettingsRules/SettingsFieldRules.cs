using System.Globalization;

namespace HyperVmware.SettingsRules;

/// <summary>
/// The validation rules for the advanced fields of the settings dialog: Storage QoS, virtual NUMA, video resolution
/// and bandwidth weight. Each method gives null when the values are correct, or else the error text for the user.
/// The class does not use WPF or WMI, so the tests can run on all platforms.
/// </summary>
public static class SettingsFieldRules
{
    /// <summary>The largest IOPS value that the dialog accepts. Hyper-V counts IOPS in normalized 8 KB operations.</summary>
    public const long MaximumIops = 1_000_000_000;

    /// <summary>The smallest guest screen width.</summary>
    public const int MinimumWidth = 640;

    /// <summary>The largest guest screen width.</summary>
    public const int MaximumWidth = 7680;

    /// <summary>The smallest guest screen height.</summary>
    public const int MinimumHeight = 480;

    /// <summary>The largest guest screen height.</summary>
    public const int MaximumHeight = 4320;

    /// <summary>The most virtual processors in one virtual NUMA node.</summary>
    public const int MaximumProcessorsPerNode = 240;

    /// <summary>The most virtual NUMA nodes in one virtual socket.</summary>
    public const int MaximumNodesPerSocket = 64;

    /// <summary>The smallest memory of one virtual NUMA node, in megabytes.</summary>
    public const long MinimumMemoryPerNodeMB = 64;

    /// <summary>The largest memory of one virtual NUMA node (12 TB), in megabytes.</summary>
    public const long MaximumMemoryPerNodeMB = 12L * 1024 * 1024;

    /// <summary>The screen sizes in the drop-down list of the Display page, smallest first.</summary>
    public static IReadOnlyList<(int Width, int Height)> ResolutionPresets { get; } = new[]
    {
        (1024, 768), (1280, 720), (1280, 1024), (1366, 768), (1600, 900), (1920, 1080), (2560, 1440), (3840, 2160),
    };

    /// <summary>
    /// Checks the Storage QoS values of a hard disk. Zero means no reservation or no limit.
    /// </summary>
    /// <param name="minimumIops">The minimum (reserved) IOPS.</param>
    /// <param name="maximumIops">The maximum IOPS.</param>
    /// <returns>Null when the values are correct, or else the error text.</returns>
    public static string? ValidateIops(long minimumIops, long maximumIops)
    {
        if (minimumIops < 0 || maximumIops < 0)
        {
            return "The IOPS values cannot be less than zero.";
        }

        if (minimumIops > MaximumIops || maximumIops > MaximumIops)
        {
            return $"The IOPS values must be {MaximumIops.ToString("N0", CultureInfo.InvariantCulture)} or less.";
        }

        return maximumIops > 0 && minimumIops > maximumIops ? "The minimum IOPS cannot be more than the maximum IOPS." : null;
    }

    /// <summary>
    /// Checks a guest screen size.
    /// </summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <returns>Null when the size is correct, or else the error text.</returns>
    public static string? ValidateResolution(int width, int height) =>
        width < MinimumWidth || width > MaximumWidth
            ? $"The width must be from {MinimumWidth} to {MaximumWidth} pixels."
            : height < MinimumHeight || height > MaximumHeight
                ? $"The height must be from {MinimumHeight} to {MaximumHeight} pixels."
                : null;

    /// <summary>
    /// Checks the processor part of the virtual NUMA topology.
    /// </summary>
    /// <param name="processorsPerNode">The most virtual processors in one node.</param>
    /// <param name="nodesPerSocket">The most nodes in one socket.</param>
    /// <returns>Null when the values are correct, or else the error text.</returns>
    public static string? ValidateNumaProcessors(int processorsPerNode, int nodesPerSocket) =>
        processorsPerNode < 1 || processorsPerNode > MaximumProcessorsPerNode
            ? $"The processors in a NUMA node must be from 1 to {MaximumProcessorsPerNode}."
            : nodesPerSocket < 1 || nodesPerSocket > MaximumNodesPerSocket
                ? $"The NUMA nodes in a socket must be from 1 to {MaximumNodesPerSocket}."
                : null;

    /// <summary>
    /// Checks the memory part of the virtual NUMA topology.
    /// </summary>
    /// <param name="memoryPerNodeMB">The most memory in one node, in megabytes.</param>
    /// <returns>Null when the value is correct, or else the error text.</returns>
    public static string? ValidateNumaMemory(long memoryPerNodeMB) =>
        memoryPerNodeMB < MinimumMemoryPerNodeMB || memoryPerNodeMB > MaximumMemoryPerNodeMB
            ? $"The memory in a NUMA node must be from {MinimumMemoryPerNodeMB} to {MaximumMemoryPerNodeMB} MB."
            : memoryPerNodeMB % 2 != 0
                ? "The memory in a NUMA node must be a multiple of 2 MB."
                : null;

    /// <summary>
    /// Gives the number of virtual NUMA nodes that a virtual machine gets. The guest sees this number of nodes.
    /// </summary>
    /// <param name="processors">The number of virtual processors.</param>
    /// <param name="memoryMB">The startup memory in megabytes.</param>
    /// <param name="processorsPerNode">The most virtual processors in one node.</param>
    /// <param name="memoryPerNodeMB">The most memory in one node, in megabytes.</param>
    /// <returns>The number of nodes, 1 or more. 1 when a limit is zero or less.</returns>
    public static int NumaNodeCount(int processors, long memoryMB, int processorsPerNode, long memoryPerNodeMB)
    {
        if (processorsPerNode <= 0 || memoryPerNodeMB <= 0)
        {
            return 1;
        }

        long byProcessors = (Math.Max(processors, 1) + (long)processorsPerNode - 1) / processorsPerNode;
        long byMemory = (Math.Max(memoryMB, 1) + memoryPerNodeMB - 1) / memoryPerNodeMB;
        return (int)Math.Max(1, Math.Max(byProcessors, byMemory));
    }

    /// <summary>
    /// Checks the bandwidth weight of a network adapter. Zero means that the adapter uses the default flow of the switch.
    /// </summary>
    /// <param name="weight">The weight.</param>
    /// <returns>Null when the weight is correct, or else the error text.</returns>
    public static string? ValidateBandwidthWeight(int weight) =>
        weight is < 0 or > 100 ? "The bandwidth weight must be from 0 to 100." : null;

    /// <summary>
    /// Checks a single VLAN identifier.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="name">The name of the field, for the message.</param>
    /// <returns>Null when the identifier is from 1 to 4094, or else the error text.</returns>
    public static string? ValidateVlanId(int id, string name) =>
        id is < VlanIdList.MinimumId or > VlanIdList.MaximumId
            ? $"{name} must be from {VlanIdList.MinimumId} to {VlanIdList.MaximumId}."
            : null;
}
