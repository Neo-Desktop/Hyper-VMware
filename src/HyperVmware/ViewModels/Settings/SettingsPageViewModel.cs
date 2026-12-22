using HyperVmware.Models;
using HyperVmware.Models.Settings;

namespace HyperVmware.ViewModels.Settings;

/// <summary>
/// The base class of the pages of the "Virtual Machine Settings" dialog. A page shows one item of the Hardware list
/// or the Options list. It validates its values and puts them into a <see cref="VmSettingsBuilder"/>.
/// </summary>
public abstract class SettingsPageViewModel : SettingsPageBase
{
    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    protected SettingsPageViewModel(VmHardwareSettings original)
    {
        Original = original;
    }

    /// <summary>The settings that the service read. The page uses them for its start values and its limits.</summary>
    public VmHardwareSettings Original { get; }

    /// <summary>The order of the page in its list. Pages with a lower rank come first.</summary>
    public abstract int SortRank { get; }

    /// <summary>True when the virtual machine was on (or not off) when the settings were read.</summary>
    public bool IsRunning => Original.State != VmState.Off;

    /// <summary>True when this page cannot change while the virtual machine runs. Pages override this value.</summary>
    protected virtual bool LockedWhileRunning => false;

    /// <summary>True when the page is read-only: the virtual machine runs, or the settings are from a snapshot.</summary>
    public override bool IsLocked => Original.IsSnapshot || NeedsPowerOff;

    /// <summary>True when the page is read-only until the user powers off the virtual machine.</summary>
    public bool NeedsPowerOff => IsRunning && LockedWhileRunning;

    /// <summary>
    /// Puts the values of the page into the builder.
    /// </summary>
    /// <param name="builder">The builder of the edited settings.</param>
    public abstract void Contribute(VmSettingsBuilder builder);
}

/// <summary>
/// The base class of a page for a device that the user can add or remove, for example a hard disk or a network adapter.
/// </summary>
public abstract class DevicePageViewModel : SettingsPageViewModel
{
    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="id">The device identifier. Use <see cref="DeviceIds.NewId"/> for a new device.</param>
    protected DevicePageViewModel(VmHardwareSettings original, string id)
        : base(original)
    {
        Id = id;
    }

    /// <summary>The device identifier.</summary>
    public string Id { get; }

    /// <summary>True when the user added the device in this dialog.</summary>
    public bool IsNew => DeviceIds.IsNew(Id);

    /// <summary>True when Hyper-V can remove the device while the virtual machine runs. Pages override this value.</summary>
    protected virtual bool HotRemovable => false;

    /// <summary>True when the user can remove the device now.</summary>
    public virtual bool CanRemove => !Original.IsSnapshot && (IsNew || !IsRunning || HotRemovable);
}

/// <summary>
/// Collects the values of all the pages and makes the edited <see cref="VmHardwareSettings"/>.
/// The device lists start empty. Each device page adds its device.
/// </summary>
public sealed class VmSettingsBuilder
{
    private readonly VmHardwareSettings _original;

    /// <summary>
    /// Makes the builder. The single settings (for example memory) start with the original values.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    public VmSettingsBuilder(VmHardwareSettings original)
    {
        _original = original;
        General = original.General;
        AutomaticActions = original.AutomaticActions;
        Checkpoints = original.Checkpoints;
        Firmware = original.Firmware;
        Security = original.Security;
        Processor = original.Processor;
        Memory = original.Memory;
        IntegrationServices = original.IntegrationServices;
        Floppy = original.Floppy;
        Video = original.Video;
        Battery = original.Battery;
        AutoProtect = original.AutoProtect;
        PowerOff = original.PowerOff;
    }

    /// <summary>The display settings. The Display page sets them. Null when the virtual machine has no synthetic display.</summary>
    public VideoSettings? Video { get; set; }

    /// <summary>The battery settings. The Battery page sets them. Null when the host does not support a virtual battery.</summary>
    public BatterySettings? Battery { get; set; }

    /// <summary>The general settings.</summary>
    public GeneralSettings General { get; set; }

    /// <summary>The automatic actions.</summary>
    public AutomaticActionSettings AutomaticActions { get; set; }

    /// <summary>The checkpoint settings.</summary>
    public CheckpointSettings Checkpoints { get; set; }

    /// <summary>The firmware settings.</summary>
    public FirmwareSettings Firmware { get; set; }

    /// <summary>The security settings.</summary>
    public SecuritySettings Security { get; set; }

    /// <summary>The processor settings.</summary>
    public ProcessorSettings Processor { get; set; }

    /// <summary>The memory settings.</summary>
    public MemorySettings Memory { get; set; }

    /// <summary>The integration services.</summary>
    public IReadOnlyList<IntegrationServiceSetting> IntegrationServices { get; set; }

    /// <summary>The controllers. Each controller page adds its controller. IDE controllers have no page, so they start in the list.</summary>
    public List<StorageControllerSettings> Controllers { get; } = new();

    /// <summary>The drives.</summary>
    public List<DriveSettings> Drives { get; } = new();

    /// <summary>The network adapters.</summary>
    public List<NetworkAdapterSettings> NetworkAdapters { get; } = new();

    /// <summary>The floppy drive. The floppy page sets it. Null when the virtual machine has no floppy drive.</summary>
    public FloppyDriveSettings? Floppy { get; set; }

    /// <summary>The COM ports.</summary>
    public List<ComPortSettings> ComPorts { get; } = new();

    /// <summary>The AutoProtect settings.</summary>
    public Models.Snapshots.AutoProtectSettings AutoProtect { get; set; }

    /// <summary>The snapshot action at power off.</summary>
    public Models.Snapshots.PowerOffSettings PowerOff { get; set; }

    /// <summary>The GPU partition adapters.</summary>
    public List<GpuPartitionSettings> GpuPartitions { get; } = new();

    /// <summary>The assigned PCI Express devices.</summary>
    public List<AssignedDeviceSettings> AssignedDevices { get; } = new();

    /// <summary>The virtual Fibre Channel adapters.</summary>
    public List<FibreChannelAdapterSettings> FibreChannelAdapters { get; } = new();

    /// <summary>
    /// Makes the edited settings. When the virtual machine has passthrough devices, the method also sets
    /// the values that Hyper-V needs for them (see <see cref="PassthroughRequirements"/>).
    /// </summary>
    /// <returns>The settings with all the values of the pages.</returns>
    public VmHardwareSettings Build() => PassthroughRequirements.Apply(_original with
    {
        General = General,
        AutomaticActions = AutomaticActions,
        Checkpoints = Checkpoints,
        Firmware = Firmware,
        Security = Security,
        Processor = Processor,
        Memory = Memory,
        IntegrationServices = IntegrationServices,
        Controllers = _original.Controllers.Where(c => c.Kind == ControllerKind.Ide).Concat(Controllers).ToList(),
        Drives = Drives.ToList(),
        NetworkAdapters = NetworkAdapters.ToList(),
        ComPorts = ComPorts.ToList(),
        Floppy = Floppy,
        Video = Video,
        Battery = Battery,
        GpuPartitions = GpuPartitions.ToList(),
        AssignedDevices = AssignedDevices.ToList(),
        AutoProtect = AutoProtect,
        PowerOff = PowerOff,
        FibreChannelAdapters = FibreChannelAdapters.ToList(),
    });
}
