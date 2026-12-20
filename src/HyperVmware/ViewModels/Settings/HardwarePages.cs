using HyperVmware.Models.Settings;
using HyperVmware.SettingsRules;

namespace HyperVmware.ViewModels.Settings;

/// <summary>
/// The "Memory" hardware page: startup memory and dynamic memory.
/// </summary>
public sealed class MemoryPageViewModel : SettingsPageViewModel
{
    /// <summary>The smallest memory size that Hyper-V accepts, in megabytes.</summary>
    public const long MinimumMB = 32;

    /// <summary>The largest memory size for a virtual machine (12 TB), in megabytes.</summary>
    public const long MaximumMB = 12L * 1024 * 1024;

    private long _startupMB;
    private bool _dynamic;
    private long _minimumMB;
    private long _maximumMB;
    private int _bufferPercent;
    private int _weight;
    private long _numaMemoryMB;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    public MemoryPageViewModel(VmHardwareSettings original)
        : base(original)
    {
        MemorySettings m = original.Memory;
        _startupMB = m.StartupMB;
        _dynamic = m.DynamicMemory;
        _minimumMB = m.MinimumMB;
        _maximumMB = m.MaximumMB;
        _bufferPercent = m.BufferPercent;
        _weight = m.Weight;
        _numaMemoryMB = m.NumaMemoryPerNodeMB > 0 ? m.NumaMemoryPerNodeMB : original.HostNuma?.MemoryPerNodeMB ?? 0;
        HasNuma = _numaMemoryMB > 0;
        UseHardwareTopologyCommand = new DelegateCommand(
            _ => NumaMemoryPerNodeMB = Original.HostNuma!.MemoryPerNodeMB,
            _ => CanEditNuma && Original.HostNuma is not null);
    }

    /// <summary>The sizes in the drop-down lists, in megabytes.</summary>
    public static IReadOnlyList<Choice<long>> Presets { get; } =
        new long[] { 512, 1024, 2048, 4096, 6144, 8192, 12288, 16384, 24576, 32768, 65536, 131072 }
            .Select(mb => new Choice<long>(mb, SizeText.FromMegabytes(mb)))
            .ToList();

    /// <inheritdoc />
    public override string Title => "Memory";

    /// <inheritdoc />
    public override string Glyph => "\uEEA0";

    /// <inheritdoc />
    public override string Summary => SizeText.FromMegabytes(StartupMB) + (DynamicMemory ? " (dynamic)" : string.Empty);

    /// <inheritdoc />
    public override int SortRank => 0;

    /// <summary>The startup memory in megabytes.</summary>
    public long StartupMB
    {
        get => _startupMB;
        set => Edit(ref _startupMB, value);
    }

    /// <summary>True when dynamic memory is on.</summary>
    public bool DynamicMemory
    {
        get => _dynamic;
        set
        {
            if (Edit(ref _dynamic, value))
            {
                OnPropertyChanged(nameof(CanEditNuma));
            }
        }
    }

    /// <summary>True when the host gives the virtual NUMA values. Then the page shows the NUMA group.</summary>
    public bool HasNuma { get; }

    /// <summary>
    /// The most memory in one virtual NUMA node, in megabytes. Hyper-V uses virtual NUMA only with static memory.
    /// </summary>
    public long NumaMemoryPerNodeMB
    {
        get => _numaMemoryMB;
        set => Edit(ref _numaMemoryMB, value);
    }

    /// <summary>True when the NUMA value can change: the virtual machine is off and dynamic memory is off.</summary>
    public bool CanEditNuma => !IsRunning && !DynamicMemory;

    /// <summary>Sets the NUMA value to the value that matches the hardware of the host.</summary>
    public DelegateCommand UseHardwareTopologyCommand { get; }

    /// <summary>The minimum memory in megabytes.</summary>
    public long MinimumMemoryMB
    {
        get => _minimumMB;
        set => Edit(ref _minimumMB, value);
    }

    /// <summary>The maximum memory in megabytes.</summary>
    public long MaximumMemoryMB
    {
        get => _maximumMB;
        set => Edit(ref _maximumMB, value);
    }

    /// <summary>The memory buffer in percent.</summary>
    public int BufferPercent
    {
        get => _bufferPercent;
        set => Edit(ref _bufferPercent, value);
    }

    /// <summary>The memory weight (0 to 10000). A higher weight gets memory first.</summary>
    public int Weight
    {
        get => _weight;
        set => Edit(ref _weight, value);
    }

    /// <summary>
    /// True when the startup memory can change. While the virtual machine runs, Hyper-V can change only static memory.
    /// </summary>
    public bool CanEditStartup => !IsRunning || !Original.Memory.DynamicMemory;

    /// <summary>True when dynamic memory can be turned on or off. Hyper-V needs the virtual machine to be off.</summary>
    public bool CanEditDynamic => !IsRunning;

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder) =>
        builder.Memory = new MemorySettings(StartupMB, DynamicMemory, MinimumMemoryMB, MaximumMemoryMB, BufferPercent, Weight)
        {
            // An unchanged value stays as Hyper-V gave it, so that the plan does not see a change.
            NumaMemoryPerNodeMB = NumaMemoryPerNodeMB == (Original.HostNuma?.MemoryPerNodeMB ?? 0) && Original.Memory.NumaMemoryPerNodeMB == 0
                ? 0
                : NumaMemoryPerNodeMB,
        };

    /// <inheritdoc />
    protected override string? Validate()
    {
        string? error = Range(StartupMB, MinimumMB, MaximumMB, "The memory (MB)")
            ?? (StartupMB % 2 != 0 ? "The memory must be a multiple of 2 MB." : null)
            ?? Range(Weight, 0, 10000, "The memory weight")
            ?? (HasNuma && !DynamicMemory ? SettingsFieldRules.ValidateNumaMemory(NumaMemoryPerNodeMB) : null);
        if (error is not null || !DynamicMemory)
        {
            return error;
        }

        return Range(MinimumMemoryMB, MinimumMB, StartupMB, "The minimum memory (MB)")
            ?? Range(MaximumMemoryMB, StartupMB, MaximumMB, "The maximum memory (MB)")
            ?? (MinimumMemoryMB % 2 != 0 || MaximumMemoryMB % 2 != 0 ? "The minimum and maximum memory must be multiples of 2 MB." : null)
            ?? Range(BufferPercent, 5, 2000, "The memory buffer (%)");
    }
}

/// <summary>
/// The "Processors" hardware page: number of processors, resource control and processor features.
/// </summary>
public sealed class ProcessorPageViewModel : SettingsPageViewModel
{
    private int _count;
    private double _reserve;
    private double _limit;
    private int _weight;
    private bool _compatibility;
    private bool _olderOs;
    private bool _nested;
    private int _threadsPerCore;
    private bool _hostProtection;
    private int _numaProcessors;
    private int _numaNodes;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    public ProcessorPageViewModel(VmHardwareSettings original)
        : base(original)
    {
        NumaTopology? host = original.HostNuma;
        _numaProcessors = original.Processor.NumaProcessorsPerNode > 0 ? original.Processor.NumaProcessorsPerNode : host?.ProcessorsPerNode ?? 0;
        _numaNodes = original.Processor.NumaNodesPerSocket > 0 ? original.Processor.NumaNodesPerSocket : host?.NodesPerSocket ?? 0;
        HasNuma = _numaProcessors > 0 && _numaNodes > 0;
        UseHardwareTopologyCommand = new DelegateCommand(
            _ =>
            {
                NumaProcessorsPerNode = Original.HostNuma!.ProcessorsPerNode;
                NumaNodesPerSocket = Original.HostNuma.NodesPerSocket;
            },
            _ => CanEditTopology && Original.HostNuma is not null);

        ProcessorSettings p = original.Processor;
        _count = p.Count;
        _reserve = p.ReservePercent;
        _limit = p.LimitPercent;
        _weight = p.Weight;
        _compatibility = p.CompatibilityForMigration;
        _olderOs = p.CompatibilityForOlderOperatingSystems;
        _nested = p.NestedVirtualization;
        _threadsPerCore = p.ThreadsPerCore;
        _hostProtection = p.HostResourceProtection;
    }

    /// <summary>The processor counts in the drop-down list.</summary>
    public static IReadOnlyList<int> CountPresets { get; } = new[] { 1, 2, 4, 6, 8, 12, 16, 24, 32, 48, 64 };

    /// <summary>The choices for the hardware threads per core.</summary>
    public static IReadOnlyList<Choice<int>> ThreadChoices { get; } = new[]
    {
        new Choice<int>(0, "Same as the host"),
        new Choice<int>(1, "1 (no simultaneous multithreading)"),
        new Choice<int>(2, "2"),
    };

    /// <inheritdoc />
    public override string Title => "Processors";

    /// <inheritdoc />
    public override string Glyph => "\uE950";

    /// <inheritdoc />
    public override string Summary => Count.ToString(System.Globalization.CultureInfo.CurrentCulture);

    /// <inheritdoc />
    public override int SortRank => 1;

    /// <summary>The most virtual processors for the generation: 64 for generation 1, 240 for generation 2.</summary>
    public int MaximumCount => Original.Generation == 1 ? 64 : 240;

    /// <summary>The number of virtual processors.</summary>
    public int Count
    {
        get => _count;
        set
        {
            if (Edit(ref _count, value))
            {
                OnPropertyChanged(nameof(NumaSummary));
            }
        }
    }

    /// <summary>The percent of the host resources that is kept for the virtual machine.</summary>
    public double ReservePercent
    {
        get => _reserve;
        set => Edit(ref _reserve, value);
    }

    /// <summary>The maximum percent of the host resources for the virtual machine.</summary>
    public double LimitPercent
    {
        get => _limit;
        set => Edit(ref _limit, value);
    }

    /// <summary>The relative weight (1 to 10000).</summary>
    public int Weight
    {
        get => _weight;
        set => Edit(ref _weight, value);
    }

    /// <summary>True to limit the processor features for live migration to a different processor.</summary>
    public bool CompatibilityForMigration
    {
        get => _compatibility;
        set => Edit(ref _compatibility, value);
    }

    /// <summary>True to limit the processor functions for an older operating system such as Windows NT 4.0.</summary>
    public bool CompatibilityForOlderOperatingSystems
    {
        get => _olderOs;
        set => Edit(ref _olderOs, value);
    }

    /// <summary>True to expose the virtualization extensions (Intel VT-x or AMD-V) to the guest.</summary>
    public bool NestedVirtualization
    {
        get => _nested;
        set => Edit(ref _nested, value);
    }

    /// <summary>The hardware threads per core. Zero means the host value.</summary>
    public int ThreadsPerCore
    {
        get => _threadsPerCore;
        set => Edit(ref _threadsPerCore, value);
    }

    /// <summary>True to turn on host resource protection.</summary>
    public bool HostResourceProtection
    {
        get => _hostProtection;
        set => Edit(ref _hostProtection, value);
    }

    /// <summary>True when the processor count and features can change. Hyper-V needs the virtual machine to be off.</summary>
    public bool CanEditTopology => !IsRunning;

    /// <summary>True when the host gives the virtual NUMA values. Then the page shows the NUMA group.</summary>
    public bool HasNuma { get; }

    /// <summary>The most virtual processors in one virtual NUMA node.</summary>
    public int NumaProcessorsPerNode
    {
        get => _numaProcessors;
        set
        {
            if (Edit(ref _numaProcessors, value))
            {
                OnPropertyChanged(nameof(NumaSummary));
            }
        }
    }

    /// <summary>The most virtual NUMA nodes in one virtual socket.</summary>
    public int NumaNodesPerSocket
    {
        get => _numaNodes;
        set
        {
            if (Edit(ref _numaNodes, value))
            {
                OnPropertyChanged(nameof(NumaSummary));
            }
        }
    }

    /// <summary>
    /// The virtual NUMA topology that the guest sees with these values and the memory that the service read,
    /// for example "With the current memory, the guest sees 2 NUMA nodes in 1 socket.".
    /// </summary>
    public string NumaSummary
    {
        get
        {
            MemorySettings memory = Original.Memory;
            long memoryPerNode = memory.NumaMemoryPerNodeMB > 0 ? memory.NumaMemoryPerNodeMB : Original.HostNuma?.MemoryPerNodeMB ?? 0;
            int nodes = SettingsFieldRules.NumaNodeCount(Count, memory.StartupMB, NumaProcessorsPerNode, memoryPerNode);
            int sockets = NumaNodesPerSocket > 0 ? (nodes + NumaNodesPerSocket - 1) / NumaNodesPerSocket : 1;
            return $"With the current memory, the guest sees {nodes} NUMA node{(nodes == 1 ? string.Empty : "s")} in {sockets} socket{(sockets == 1 ? string.Empty : "s")}.";
        }
    }

    /// <summary>Sets the NUMA values to the values that match the hardware of the host.</summary>
    public DelegateCommand UseHardwareTopologyCommand { get; }

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder)
    {
        // Unchanged values stay as Hyper-V gave them, so that the plan does not see a change.
        ProcessorSettings original = Original.Processor;
        bool numaChanged = NumaProcessorsPerNode != (original.NumaProcessorsPerNode > 0 ? original.NumaProcessorsPerNode : Original.HostNuma?.ProcessorsPerNode ?? 0)
            || NumaNodesPerSocket != (original.NumaNodesPerSocket > 0 ? original.NumaNodesPerSocket : Original.HostNuma?.NodesPerSocket ?? 0);
        builder.Processor = new ProcessorSettings(
            Count, ReservePercent, LimitPercent, Weight, CompatibilityForMigration, NestedVirtualization, ThreadsPerCore, HostResourceProtection)
        {
            CompatibilityForOlderOperatingSystems = CompatibilityForOlderOperatingSystems,
            NumaProcessorsPerNode = numaChanged ? NumaProcessorsPerNode : original.NumaProcessorsPerNode,
            NumaNodesPerSocket = numaChanged ? NumaNodesPerSocket : original.NumaNodesPerSocket,
        };
    }

    /// <inheritdoc />
    protected override string? Validate() =>
        Range(Count, 1, MaximumCount, "The number of processors")
        ?? Range(ReservePercent, 0, 100, "The reserve (%)")
        ?? Range(LimitPercent, 0, 100, "The limit (%)")
        ?? (ReservePercent > LimitPercent ? "The reserve cannot be more than the limit." : null)
        ?? Range(Weight, 1, 10000, "The relative weight")
        ?? Range(ThreadsPerCore, 0, 2, "The threads per core")
        ?? (HasNuma ? SettingsFieldRules.ValidateNumaProcessors(NumaProcessorsPerNode, NumaNodesPerSocket) : null);
}

/// <summary>
/// The page of a serial (COM) port. The port can connect to a named pipe.
/// </summary>
public sealed class ComPortPageViewModel : SettingsPageViewModel
{
    private readonly ComPortSettings _port;
    private string _pipePath;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="port">The port.</param>
    public ComPortPageViewModel(VmHardwareSettings original, ComPortSettings port)
        : base(original)
    {
        _port = port;
        _pipePath = port.PipePath;
    }

    /// <inheritdoc />
    public override string Title => $"Serial Port {_port.Number}";

    /// <inheritdoc />
    public override string Glyph => "\uE88E";

    /// <inheritdoc />
    public override string Summary => PipePath.Length == 0 ? "Not connected" : $"Using named pipe {PipePath}";

    /// <inheritdoc />
    public override int SortRank => 60 + _port.Number;

    /// <summary>The named pipe path, for example \\.\pipe\com1. Empty when not connected.</summary>
    public string PipePath
    {
        get => _pipePath;
        set => Edit(ref _pipePath, value);
    }

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder) => builder.ComPorts.Add(_port with { PipePath = PipePath.Trim() });

    /// <inheritdoc />
    protected override string? Validate()
    {
        string path = PipePath.Trim();
        return path.Length == 0 || (path.StartsWith(@"\\", StringComparison.Ordinal) && path.Contains(@"\pipe\", StringComparison.OrdinalIgnoreCase))
            ? null
            : @"Type a named pipe path, for example \\.\pipe\com1.";
    }
}
