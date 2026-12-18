using HyperVmware.Models.Settings;

namespace HyperVmware.ViewModels.Settings;

/// <summary>
/// The base class of the pages for passthrough devices: GPU partition adapters and assigned PCI devices.
/// Hyper-V adds, changes and removes these devices only while the virtual machine is off.
/// When the user applies, the editor also sets the values that these devices need (see <see cref="PassthroughRequirements"/>).
/// </summary>
public abstract class PassthroughDevicePageViewModel : DevicePageViewModel
{
    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="id">The device identifier.</param>
    protected PassthroughDevicePageViewModel(VmHardwareSettings original, string id)
        : base(original, id)
    {
    }

    /// <summary>The text that tells the user which other settings change when the device is applied.</summary>
    public static string RequirementsNote { get; } =
        "Hyper-V can add or remove this device only while the virtual machine is off. When you apply, the dialog also sets "
        + "\"When the host shuts down\" to \"Turn off the virtual machine\", turns on guest-controlled cache types, and sets the "
        + $"memory-mapped I/O space to a minimum of {PassthroughRequirements.LowMmioGapMB} MB (below 4 GB) and "
        + $"{PassthroughRequirements.HighMmioGapMB} MB (above 4 GB).";

    /// <summary>The memory-mapped I/O settings that the virtual machine has now, as text.</summary>
    public string MmioText =>
        $"Below 4 GB: {Original.Mmio.LowMmioGapMB} MB. Above 4 GB: {Original.Mmio.HighMmioGapMB} MB. "
        + $"Guest-controlled cache types: {(Original.Mmio.GuestControlledCacheTypes ? "on" : "off")}.";

    /// <inheritdoc />
    protected override bool LockedWhileRunning => true;
}

/// <summary>
/// One row of the GPU partition resources: the minimum, maximum and optimal amount of one resource.
/// </summary>
public sealed class GpuResourceRow : ObservableObject
{
    private readonly Action _changed;
    private ulong _minimum;
    private ulong _maximum;
    private ulong _optimal;

    /// <summary>
    /// Makes the row.
    /// </summary>
    /// <param name="name">The resource name, for example "VRAM".</param>
    /// <param name="range">The start values.</param>
    /// <param name="changed">Called after each change, so that the page validates again.</param>
    public GpuResourceRow(string name, GpuResourceRange range, Action changed)
    {
        Name = name;
        _changed = changed;
        Set(range);
    }

    /// <summary>The resource name.</summary>
    public string Name { get; }

    /// <summary>The minimum amount.</summary>
    public ulong Minimum
    {
        get => _minimum;
        set => Change(ref _minimum, value);
    }

    /// <summary>The maximum amount.</summary>
    public ulong Maximum
    {
        get => _maximum;
        set => Change(ref _maximum, value);
    }

    /// <summary>The optimal amount.</summary>
    public ulong Optimal
    {
        get => _optimal;
        set => Change(ref _optimal, value);
    }

    /// <summary>The values of the row.</summary>
    public GpuResourceRange Range => new(Minimum, Maximum, Optimal);

    /// <summary>
    /// Sets all three values without a change call.
    /// </summary>
    /// <param name="range">The new values.</param>
    public void Set(GpuResourceRange range)
    {
        SetProperty(ref _minimum, range.Minimum, nameof(Minimum));
        SetProperty(ref _maximum, range.Maximum, nameof(Maximum));
        SetProperty(ref _optimal, range.Optimal, nameof(Optimal));
    }

    /// <summary>
    /// Sets one value and tells the page.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <param name="value">The new value.</param>
    /// <param name="propertyName">The property name. The compiler supplies it.</param>
    private void Change(ref ulong field, ulong value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (SetProperty(ref field, value, propertyName))
        {
            _changed();
        }
    }
}

/// <summary>
/// The page of a GPU partition adapter (GPU-P). The user selects a host GPU, or lets Hyper-V select one,
/// and can set the partition resources.
/// </summary>
public sealed class GpuPartitionPageViewModel : PassthroughDevicePageViewModel
{
    /// <summary>The value in the GPU list that lets Hyper-V select the GPU.</summary>
    public const string AnyGpu = "";

    private readonly GpuPartitionSettings _gpu;
    private string _gpuPath;
    private bool _customResources;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="gpu">The GPU partition.</param>
    public GpuPartitionPageViewModel(VmHardwareSettings original, GpuPartitionSettings gpu)
        : base(original, gpu.Id)
    {
        _gpu = gpu;
        _gpuPath = gpu.GpuPath;
        _customResources = gpu.Resources is not null;

        var choices = new List<Choice<string>> { new(AnyGpu, "Any GPU (Hyper-V selects)") };
        choices.AddRange(original.AvailableGpus.Select(g => new Choice<string>(g.Path, g.Name)));
        if (gpu.GpuPath.Length > 0 && !choices.Any(c => string.Equals(c.Value, gpu.GpuPath, StringComparison.OrdinalIgnoreCase)))
        {
            choices.Add(new Choice<string>(gpu.GpuPath, gpu.GpuPath));
        }

        GpuChoices = choices;
        GpuPartitionResources start = gpu.Resources ?? DefaultsFor(gpu.GpuPath);
        Resources = start.Items().Select(i => new GpuResourceRow(i.Name, i.Range, Refresh)).ToList();
        UseDefaultsCommand = new DelegateCommand(_ => UseGpuDefaults(), _ => CustomResources && IsEditable);
    }

    /// <inheritdoc />
    public override string Title => "GPU Partition";

    /// <inheritdoc />
    public override string Glyph => "\uE7F4";

    /// <inheritdoc />
    public override string Summary => GpuChoices.FirstOrDefault(c => c.Value == GpuPath)?.Text ?? GpuPath;

    /// <inheritdoc />
    public override int SortRank => 60;

    /// <summary>The GPUs that the user can select, with "Any GPU" first.</summary>
    public IReadOnlyList<Choice<string>> GpuChoices { get; }

    /// <summary>The WMI path of the selected GPU, or <see cref="AnyGpu"/>.</summary>
    public string GpuPath
    {
        get => _gpuPath;
        set => Edit(ref _gpuPath, value ?? AnyGpu);
    }

    /// <summary>True to set the partition resources. False to use the values of the host GPU.</summary>
    public bool CustomResources
    {
        get => _customResources;
        set
        {
            if (Edit(ref _customResources, value))
            {
                UseDefaultsCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>The partition resources: VRAM, encode, decode and compute.</summary>
    public IReadOnlyList<GpuResourceRow> Resources { get; }

    /// <summary>Sets the resource rows to the values of the selected GPU.</summary>
    public DelegateCommand UseDefaultsCommand { get; }

    /// <summary>True when the host has no GPU that Hyper-V can partition.</summary>
    public bool NoHostGpu => Original.AvailableGpus.Count == 0;

    /// <summary>
    /// Sets the resource rows to the values that the selected GPU gives to one partition.
    /// </summary>
    public void UseGpuDefaults()
    {
        GpuPartitionResources defaults = DefaultsFor(GpuPath);
        int i = 0;
        foreach ((_, GpuResourceRange range) in defaults.Items())
        {
            Resources[i++].Set(range);
        }

        Refresh();
    }

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder) => builder.GpuPartitions.Add(_gpu with
    {
        GpuPath = GpuPath,

        // For a partition that exists, "not custom" keeps the values that Hyper-V has.
        Resources = CustomResources ? BuildResources() : IsNew ? null : _gpu.Resources,
    });

    /// <inheritdoc />
    protected override string? Validate()
    {
        if (!CustomResources)
        {
            return null;
        }

        foreach (GpuResourceRow row in Resources)
        {
            if (!row.Range.IsOrdered)
            {
                return $"{row.Name}: the values must be minimum, then optimal, then maximum (minimum <= optimal <= maximum).";
            }
        }

        return Resources[0].Maximum == 0 ? "VRAM: the maximum must be more than zero." : null;
    }

    /// <summary>
    /// Gives the default resources of a GPU. For "Any GPU", the method uses the first GPU of the host.
    /// </summary>
    /// <param name="path">The WMI path of the GPU, or <see cref="AnyGpu"/>.</param>
    /// <returns>The resources, or all zero when the host has no GPU.</returns>
    private GpuPartitionResources DefaultsFor(string path) =>
        (Original.AvailableGpus.FirstOrDefault(g => string.Equals(g.Path, path, StringComparison.OrdinalIgnoreCase))
            ?? Original.AvailableGpus.FirstOrDefault())?.Defaults
        ?? GpuPartitionResources.None;

    /// <summary>
    /// Makes the resources record from the rows.
    /// </summary>
    /// <returns>The resources.</returns>
    private GpuPartitionResources BuildResources() =>
        new(Resources[0].Range, Resources[1].Range, Resources[2].Range, Resources[3].Range);
}

/// <summary>
/// The page of a host PCI Express device that is assigned to the virtual machine with Discrete Device Assignment (DDA).
/// For a new assignment, the user selects one of the devices that are dismounted from the host.
/// An assignment that exists cannot change. To use a different device, remove the assignment and add a new one.
/// </summary>
public sealed class PciDevicePageViewModel : PassthroughDevicePageViewModel
{
    private readonly AssignedDeviceSettings _device;
    private readonly Func<PciDevicePageViewModel, IReadOnlyList<HostPciDevice>> _freeDevices;
    private HostPciDevice? _selected;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="device">The assignment.</param>
    /// <param name="freeDevices">Gives the host devices that no other page uses.</param>
    public PciDevicePageViewModel(
        VmHardwareSettings original, AssignedDeviceSettings device, Func<PciDevicePageViewModel, IReadOnlyList<HostPciDevice>> freeDevices)
        : base(original, device.Id)
    {
        _device = device;
        _freeDevices = freeDevices;
        _selected = original.AvailablePciDevices.FirstOrDefault(d => string.Equals(d.Path, device.DevicePath, StringComparison.OrdinalIgnoreCase))
            ?? (device.DevicePath.Length > 0 ? new HostPciDevice(device.DevicePath, string.Empty, device.LocationPath, string.Empty) : null);
    }

    /// <inheritdoc />
    public override string Title => "PCI Device";

    /// <inheritdoc />
    public override string Glyph => "\uE950";

    /// <inheritdoc />
    public override string Summary => SelectedDevice?.DisplayName ?? "No device";

    /// <inheritdoc />
    public override int SortRank => 61;

    /// <summary>True when the user can select the device. Only a new assignment can change.</summary>
    public bool CanChooseDevice => IsNew && IsEditable;

    /// <summary>The devices that the user can select: the selected device and the free devices of the host.</summary>
    public IReadOnlyList<HostPciDevice> DeviceChoices
    {
        get
        {
            var list = new List<HostPciDevice>();
            if (SelectedDevice is { } current)
            {
                list.Add(current);
            }

            list.AddRange(_freeDevices(this).Where(d => !string.Equals(d.Path, SelectedDevice?.Path, StringComparison.OrdinalIgnoreCase)));
            return list;
        }
    }

    /// <summary>The selected host device. Null when no device is selected.</summary>
    public HostPciDevice? SelectedDevice
    {
        get => _selected;
        set => Edit(ref _selected, value);
    }

    /// <summary>The WMI path of the selected device, or an empty text.</summary>
    public string DevicePath => SelectedDevice?.Path ?? string.Empty;

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder) => builder.AssignedDevices.Add(
        SelectedDevice is { } device && IsNew
            ? _device with { DevicePath = device.Path, LocationPath = device.LocationPath }
            : _device);

    /// <summary>
    /// Sends a change event for <see cref="DeviceChoices"/>. The editor calls this when other pages select a device.
    /// </summary>
    public void RefreshChoices() => OnPropertyChanged(nameof(DeviceChoices));

    /// <inheritdoc />
    protected override string? Validate() =>
        IsNew && SelectedDevice is null
            ? "Select a device. Only devices that are dismounted from the host show in the list (Dismount-VMHostAssignableDevice)."
            : null;
}
