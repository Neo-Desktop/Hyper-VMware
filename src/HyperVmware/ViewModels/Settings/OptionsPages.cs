using System.Collections.ObjectModel;
using HyperVmware.Models;
using HyperVmware.Models.Settings;
using HyperVmware.Models.Snapshots;
using HyperVmware.Services.Settings;

namespace HyperVmware.ViewModels.Settings;

/// <summary>
/// The "General" options page: name, notes and file locations.
/// </summary>
public sealed class GeneralPageViewModel : SettingsPageViewModel
{
    /// <summary>The longest name that Hyper-V accepts.</summary>
    public const int MaxNameLength = 100;

    private string _name;
    private string _notes;
    private string _smartPagingPath;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    public GeneralPageViewModel(VmHardwareSettings original)
        : base(original)
    {
        _name = original.General.Name;
        _notes = original.General.Notes;
        _smartPagingPath = original.General.SmartPagingPath;
    }

    /// <inheritdoc />
    public override string Title => "General";

    /// <inheritdoc />
    public override string Glyph => "\uE946";

    /// <inheritdoc />
    public override string Summary => Name;

    /// <inheritdoc />
    public override int SortRank => 0;

    /// <summary>The display name of the virtual machine.</summary>
    public string Name
    {
        get => _name;
        set => Edit(ref _name, value);
    }

    /// <summary>The notes text.</summary>
    public string Notes
    {
        get => _notes;
        set => Edit(ref _notes, value);
    }

    /// <summary>The folder for the smart paging file.</summary>
    public string SmartPagingPath
    {
        get => _smartPagingPath;
        set => Edit(ref _smartPagingPath, value);
    }

    /// <summary>True when the file locations can change. Hyper-V needs the virtual machine to be off.</summary>
    public bool CanEditPaths => !IsRunning;

    /// <summary>The generation as text, for example "Generation 2 (UEFI)".</summary>
    public string GenerationText => Original.Generation == 1 ? "Generation 1 (BIOS)" : "Generation 2 (UEFI)";

    /// <summary>The configuration version.</summary>
    public string Version => Original.Version;

    /// <summary>The folder of the configuration files.</summary>
    public string ConfigurationPath => Original.ConfigurationPath;

    /// <summary>The virtual machine GUID.</summary>
    public string VmId => Original.VmId;

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder) =>
        builder.General = new GeneralSettings(Name.Trim(), Notes, SmartPagingPath.Trim());

    /// <inheritdoc />
    protected override string? Validate()
    {
        string name = Name.Trim();
        if (name.Length == 0)
        {
            return "Type a name for the virtual machine.";
        }

        return name.Length > MaxNameLength ? $"The name must have {MaxNameLength} characters or fewer." : null;
    }
}

/// <summary>
/// The "Automatic Start and Stop" options page: what Hyper-V does when the host starts and stops.
/// </summary>
public sealed class AutomaticActionsPageViewModel : SettingsPageViewModel
{
    private StartupAction _startAction;
    private int _startDelaySeconds;
    private StopAction _stopAction;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    public AutomaticActionsPageViewModel(VmHardwareSettings original)
        : base(original)
    {
        _startAction = original.AutomaticActions.StartAction;
        _startDelaySeconds = original.AutomaticActions.StartDelaySeconds;
        _stopAction = original.AutomaticActions.StopAction;
    }

    /// <summary>The choices for the start action.</summary>
    public static IReadOnlyList<Choice<StartupAction>> StartChoices { get; } = new[]
    {
        new Choice<StartupAction>(StartupAction.None, "Do nothing"),
        new Choice<StartupAction>(StartupAction.RestartIfPreviouslyRunning, "Start if it was running when the host stopped"),
        new Choice<StartupAction>(StartupAction.AlwaysStart, "Always start this virtual machine"),
    };

    /// <summary>The choices for the stop action.</summary>
    public static IReadOnlyList<Choice<StopAction>> StopChoices { get; } = new[]
    {
        new Choice<StopAction>(StopAction.Save, "Save the virtual machine state"),
        new Choice<StopAction>(StopAction.TurnOff, "Turn off the virtual machine"),
        new Choice<StopAction>(StopAction.ShutDown, "Shut down the guest operating system"),
    };

    /// <inheritdoc />
    public override string Title => "Start/Stop";

    /// <inheritdoc />
    public override string Glyph => "\uE7E8";

    /// <inheritdoc />
    public override string Summary => StartAction switch
    {
        StartupAction.None => "Manual start",
        StartupAction.AlwaysStart => "Always start",
        _ => "Restart if running",
    } + ", " + (StopAction switch
    {
        StopAction.TurnOff => "turn off",
        StopAction.ShutDown => "shut down",
        _ => "save",
    });

    /// <inheritdoc />
    public override int SortRank => 1;

    /// <summary>The action when the host starts.</summary>
    public StartupAction StartAction
    {
        get => _startAction;
        set => Edit(ref _startAction, value);
    }

    /// <summary>The delay before the automatic start, in seconds.</summary>
    public int StartDelaySeconds
    {
        get => _startDelaySeconds;
        set => Edit(ref _startDelaySeconds, value);
    }

    /// <summary>The action when the host stops.</summary>
    public StopAction StopAction
    {
        get => _stopAction;
        set => Edit(ref _stopAction, value);
    }

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder) =>
        builder.AutomaticActions = new AutomaticActionSettings(StartAction, StartDelaySeconds, StopAction);

    /// <inheritdoc />
    protected override string? Validate() => Range(StartDelaySeconds, 0, 86400, "The start delay (seconds)");
}

/// <summary>
/// The "Snapshots" options page. Hyper-V calls snapshots checkpoints.
/// </summary>
public sealed class CheckpointsPageViewModel : SettingsPageViewModel
{
    private CheckpointType _type;
    private bool _automaticCheckpoints;
    private string _checkpointPath;
    private PowerOffAction _powerOffAction;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    public CheckpointsPageViewModel(VmHardwareSettings original)
        : base(original)
    {
        _type = original.Checkpoints.Type;
        _automaticCheckpoints = original.Checkpoints.AutomaticCheckpoints ?? false;
        _checkpointPath = original.Checkpoints.CheckpointPath;
        _powerOffAction = original.PowerOff.Action;
    }

    /// <summary>The choices for the checkpoint type.</summary>
    public static IReadOnlyList<Choice<CheckpointType>> TypeChoices { get; } = new[]
    {
        new Choice<CheckpointType>(CheckpointType.Production, "Production (standard if production is not possible)"),
        new Choice<CheckpointType>(CheckpointType.ProductionOnly, "Production only"),
        new Choice<CheckpointType>(CheckpointType.Standard, "Standard (includes the memory state)"),
        new Choice<CheckpointType>(CheckpointType.Disabled, "Disabled"),
    };

    /// <summary>The choices for the action at power off.</summary>
    public static IReadOnlyList<Choice<PowerOffAction>> PowerOffChoices { get; } = Enum.GetValues<PowerOffAction>()
        .Select(a => new Choice<PowerOffAction>(a, PowerOffRules.TextOf(a)))
        .ToArray();

    /// <inheritdoc />
    public override string Title => "Snapshots";

    /// <inheritdoc />
    public override string Glyph => "\uE722";

    /// <inheritdoc />
    public override string Summary => Type switch
    {
        CheckpointType.Disabled => "Disabled",
        CheckpointType.Standard => "Standard",
        CheckpointType.ProductionOnly => "Production only",
        _ => "Production",
    };

    /// <inheritdoc />
    public override int SortRank => 2;

    /// <summary>The checkpoint type.</summary>
    public CheckpointType Type
    {
        get => _type;
        set
        {
            if (Edit(ref _type, value))
            {
                OnPropertyChanged(nameof(IsEnabled));
                OnPropertyChanged(nameof(PowerOffWarning));
            }
        }
    }

    /// <summary>What to do after the virtual machine powers off.</summary>
    public PowerOffAction PowerOffAction
    {
        get => _powerOffAction;
        set
        {
            if (Edit(ref _powerOffAction, value))
            {
                OnPropertyChanged(nameof(PowerOffWarning));
            }
        }
    }

    /// <summary>The caution for the selected action at power off, or null when there is none.</summary>
    public string? PowerOffWarning => PowerOffAction switch
    {
        PowerOffAction.Revert =>
            "Each time the virtual machine powers off, all the changes after its last snapshot are lost. This also applies when the guest operating system shuts itself down. "
            + "AutoProtect snapshots and automatic checkpoints are not used for the revert.",
        PowerOffAction.TakeSnapshot or PowerOffAction.Ask when !IsEnabled =>
            "The snapshot type is \"Disabled\". Select a different snapshot type, or no snapshot can be taken at power off.",
        _ => null,
    };

    /// <summary>True when checkpoints are on.</summary>
    public bool IsEnabled => Type != CheckpointType.Disabled;

    /// <summary>True when Hyper-V makes a checkpoint each time the virtual machine starts.</summary>
    public bool AutomaticCheckpoints
    {
        get => _automaticCheckpoints;
        set => Edit(ref _automaticCheckpoints, value);
    }

    /// <summary>True when the host supports automatic checkpoints.</summary>
    public bool SupportsAutomaticCheckpoints => Original.Checkpoints.AutomaticCheckpoints.HasValue;

    /// <summary>The folder for the checkpoint files.</summary>
    public string CheckpointPath
    {
        get => _checkpointPath;
        set => Edit(ref _checkpointPath, value);
    }

    /// <summary>True when the checkpoint folder can change. Hyper-V needs the virtual machine to be off.</summary>
    public bool CanEditPath => !IsRunning;

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder)
    {
        builder.Checkpoints = new CheckpointSettings(
            Type,
            SupportsAutomaticCheckpoints ? AutomaticCheckpoints : null,
            CheckpointPath.Trim());
        builder.PowerOff = new PowerOffSettings { Action = PowerOffAction };
    }
}

/// <summary>
/// The "AutoProtect" options page, as in VMware Workstation. AutoProtect takes a snapshot at a fixed interval while the
/// virtual machine and the application run. Hyper-V has no such function, so the application keeps these settings on this computer.
/// </summary>
public sealed class AutoProtectPageViewModel : SettingsPageViewModel
{
    private bool _enabled;
    private AutoProtectInterval _interval;
    private int _maxSnapshots;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    public AutoProtectPageViewModel(VmHardwareSettings original)
        : base(original)
    {
        _enabled = original.AutoProtect.Enabled;
        _interval = original.AutoProtect.Interval;
        _maxSnapshots = original.AutoProtect.MaxSnapshots;
    }

    /// <summary>The choices for the interval.</summary>
    public static IReadOnlyList<Choice<AutoProtectInterval>> IntervalChoices { get; } = Enum.GetValues<AutoProtectInterval>()
        .Select(i => new Choice<AutoProtectInterval>(i, AutoProtectRules.TextOf(i)))
        .ToArray();

    /// <inheritdoc />
    public override string Title => "AutoProtect";

    /// <inheritdoc />
    public override string Glyph => "\uE823";

    /// <inheritdoc />
    public override string Summary => AutoProtectRules.Summary(Current);

    /// <inheritdoc />
    public override int SortRank => 2;

    /// <summary>True when AutoProtect takes snapshots.</summary>
    public bool Enabled
    {
        get => _enabled;
        set => Edit(ref _enabled, value);
    }

    /// <summary>The time between two snapshots.</summary>
    public AutoProtectInterval Interval
    {
        get => _interval;
        set
        {
            if (Edit(ref _interval, value))
            {
                OnPropertyChanged(nameof(ScheduleText));
            }
        }
    }

    /// <summary>The most AutoProtect snapshots to keep.</summary>
    public int MaxSnapshots
    {
        get => _maxSnapshots;
        set
        {
            if (Edit(ref _maxSnapshots, value))
            {
                OnPropertyChanged(nameof(ScheduleText));
            }
        }
    }

    /// <summary>The text that tells how far back the AutoProtect snapshots go, for example "The snapshots cover the last 3 hours of use."</summary>
    public string ScheduleText
    {
        get
        {
            TimeSpan span = AutoProtectRules.PeriodOf(Interval) * Math.Clamp(MaxSnapshots, AutoProtectSettings.MinKept, AutoProtectSettings.MaxKept);
            string text = span.TotalDays >= 1 ? $"{span.TotalDays:0.#} days" : $"{span.TotalHours:0.#} hours";
            return $"The AutoProtect snapshots go back approximately {text} of run time.";
        }
    }

    /// <summary>
    /// True when the snapshot type on the "Snapshots" page is "Disabled". Then Hyper-V refuses the AutoProtect snapshots.
    /// </summary>
    public bool CheckpointsDisabled => Original.Checkpoints.Type == CheckpointType.Disabled;

    /// <summary>The settings with the values of the page.</summary>
    private AutoProtectSettings Current => new() { Enabled = Enabled, Interval = Interval, MaxSnapshots = MaxSnapshots };

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder) => builder.AutoProtect = Current;

    /// <inheritdoc />
    protected override string? Validate() => Enabled ? AutoProtectRules.Validate(Current) : null;
}

/// <summary>
/// The "Integration Services" options page. Integration services are the Hyper-V guest services, as VMware Tools are for VMware.
/// </summary>
public sealed class IntegrationServicesPageViewModel : SettingsPageViewModel
{
    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    public IntegrationServicesPageViewModel(VmHardwareSettings original)
        : base(original)
    {
        Services = new ObservableCollection<IntegrationServiceItem>(
            original.IntegrationServices.Select(s => new IntegrationServiceItem(s, Refresh)));
    }

    /// <summary>The services.</summary>
    public ObservableCollection<IntegrationServiceItem> Services { get; }

    /// <inheritdoc />
    public override string Title => "Integration Services";

    /// <inheritdoc />
    public override string Glyph => "\uE90F";

    /// <inheritdoc />
    public override string Summary => $"{Services.Count(s => s.Enabled)} of {Services.Count} on";

    /// <inheritdoc />
    public override int SortRank => 3;

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder) =>
        builder.IntegrationServices = Services.Select(s => s.Build()).ToList();
}

/// <summary>
/// One integration service with a check box.
/// </summary>
public sealed class IntegrationServiceItem : ObservableObject
{
    private readonly IntegrationServiceSetting _original;
    private readonly Action _changed;
    private bool _enabled;

    /// <summary>
    /// Makes the item.
    /// </summary>
    /// <param name="original">The service as the host gave it.</param>
    /// <param name="changed">Called when the user changes the check box.</param>
    public IntegrationServiceItem(IntegrationServiceSetting original, Action changed)
    {
        _original = original;
        _changed = changed;
        _enabled = original.Enabled;
    }

    /// <summary>The service name, for example "Time synchronization".</summary>
    public string Name => _original.Kind switch
    {
        IntegrationServiceKind.Shutdown => "Operating system shutdown",
        IntegrationServiceKind.TimeSync => "Time synchronization",
        IntegrationServiceKind.DataExchange => "Data exchange",
        IntegrationServiceKind.Heartbeat => "Heartbeat",
        IntegrationServiceKind.Backup => "Backup (volume shadow copy)",
        _ => "Guest services",
    };

    /// <summary>A short description of what the service does.</summary>
    public string Description => _original.Kind switch
    {
        IntegrationServiceKind.Shutdown => "Lets the host shut down the guest cleanly.",
        IntegrationServiceKind.TimeSync => "Keeps the guest clock the same as the host clock.",
        IntegrationServiceKind.DataExchange => "Shares key-value data (for example the guest IP address) with the host.",
        IntegrationServiceKind.Heartbeat => "Tells the host that the guest operates correctly.",
        IntegrationServiceKind.Backup => "Lets the host back up the guest while it runs.",
        _ => "Lets the host copy files into the guest.",
    };

    /// <summary>True when the service is on.</summary>
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (SetProperty(ref _enabled, value))
            {
                _changed();
            }
        }
    }

    /// <summary>
    /// Makes the setting record with the current state.
    /// </summary>
    /// <returns>The setting.</returns>
    public IntegrationServiceSetting Build() => _original with { Enabled = Enabled };
}

/// <summary>
/// The "Firmware" options page: boot order, secure boot (generation 2) and Num Lock (generation 1).
/// </summary>
public sealed class FirmwarePageViewModel : SettingsPageViewModel
{
    private bool _secureBoot;
    private string _templateId;
    private bool _numLock;
    private BootEntry? _selectedBoot;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    public FirmwarePageViewModel(VmHardwareSettings original)
        : base(original)
    {
        FirmwareSettings firmware = original.Firmware;
        _secureBoot = firmware.SecureBoot;
        _templateId = SecureBootTemplates.Normalize(firmware.SecureBootTemplateId);
        _numLock = firmware.NumLock;
        BootOrder = new ObservableCollection<BootEntry>(firmware.BootOrder);
        BootOrder.CollectionChanged += (_, _) => Refresh();

        var templates = SecureBootTemplates.Known.Select(t => new Choice<string>(t.Key, t.Value)).ToList();
        if (_templateId.Length > 0 && !SecureBootTemplates.Known.ContainsKey(_templateId))
        {
            templates.Add(new Choice<string>(_templateId, _templateId));
        }

        TemplateChoices = templates;
        MoveUpCommand = new DelegateCommand(_ => Move(-1), _ => CanMove(-1));
        MoveDownCommand = new DelegateCommand(_ => Move(1), _ => CanMove(1));
    }

    /// <inheritdoc />
    public override string Title => "Firmware";

    /// <inheritdoc />
    public override string Glyph => "\uE713";

    /// <inheritdoc />
    public override string Summary => IsUefi
        ? (SecureBoot ? "UEFI, Secure Boot on" : "UEFI, Secure Boot off")
        : "BIOS";

    /// <inheritdoc />
    public override int SortRank => 4;

    /// <inheritdoc />
    protected override bool LockedWhileRunning => true;

    /// <summary>True for a generation 2 (UEFI) virtual machine.</summary>
    public bool IsUefi => Original.Generation != 1;

    /// <summary>True for a generation 1 (BIOS) virtual machine.</summary>
    public bool IsBios => !IsUefi;

    /// <summary>The boot devices, first device first.</summary>
    public ObservableCollection<BootEntry> BootOrder { get; }

    /// <summary>The selected boot device.</summary>
    public BootEntry? SelectedBoot
    {
        get => _selectedBoot;
        set
        {
            if (SetProperty(ref _selectedBoot, value))
            {
                MoveUpCommand.RaiseCanExecuteChanged();
                MoveDownCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>Moves the selected boot device up.</summary>
    public DelegateCommand MoveUpCommand { get; }

    /// <summary>Moves the selected boot device down.</summary>
    public DelegateCommand MoveDownCommand { get; }

    /// <summary>True when secure boot is on.</summary>
    public bool SecureBoot
    {
        get => _secureBoot;
        set => Edit(ref _secureBoot, value);
    }

    /// <summary>The choices for the secure boot template.</summary>
    public IReadOnlyList<Choice<string>> TemplateChoices { get; }

    /// <summary>The selected secure boot template GUID.</summary>
    public string TemplateId
    {
        get => _templateId;
        set => Edit(ref _templateId, value);
    }

    /// <summary>True when Num Lock is on when the BIOS starts.</summary>
    public bool NumLock
    {
        get => _numLock;
        set => Edit(ref _numLock, value);
    }

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder)
    {
        // Keep the original text form of the template when the user did not change it.
        string original = Original.Firmware.SecureBootTemplateId;
        string template = SecureBootTemplates.Normalize(original) == TemplateId ? original : TemplateId;
        builder.Firmware = new FirmwareSettings(BootOrder.ToList(), SecureBoot, template, NumLock);
    }

    /// <summary>
    /// Tells if the selected boot device can move.
    /// </summary>
    /// <param name="offset">-1 to move up, 1 to move down.</param>
    /// <returns>True when the move is possible.</returns>
    private bool CanMove(int offset)
    {
        if (IsLocked || SelectedBoot is null)
        {
            return false;
        }

        int target = BootOrder.IndexOf(SelectedBoot) + offset;
        return target >= 0 && target < BootOrder.Count;
    }

    /// <summary>
    /// Moves the selected boot device up or down by one position.
    /// </summary>
    /// <param name="offset">-1 to move up, 1 to move down.</param>
    private void Move(int offset)
    {
        if (!CanMove(offset))
        {
            return;
        }

        BootEntry entry = SelectedBoot!;
        int index = BootOrder.IndexOf(entry);
        BootOrder.Move(index, index + offset);
        SelectedBoot = entry;
        MoveUpCommand.RaiseCanExecuteChanged();
        MoveDownCommand.RaiseCanExecuteChanged();
    }
}

/// <summary>
/// The "Access Control" options page: key protector, virtual TPM, encryption and shielding (restrictions).
/// It has the layout of the VMware Workstation "Access Control" page. Generation 2 only.
/// </summary>
public sealed class SecurityPageViewModel : SettingsPageViewModel
{
    private bool _tpmEnabled;
    private bool _encrypt;
    private bool _shielded;
    private bool _createKeyProtector;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    public SecurityPageViewModel(VmHardwareSettings original)
        : base(original)
    {
        SecuritySettings security = original.Security;
        _tpmEnabled = security.TpmEnabled;
        _encrypt = security.EncryptStateAndMigration;
        _shielded = security.Shielded;
        _createKeyProtector = security.CreateLocalKeyProtector;
        EncryptCommand = new DelegateCommand(_ => Encrypt(), _ => IsEditable && Protection == VmProtection.None);
        RemoveEncryptionCommand = new DelegateCommand(_ => RemoveEncryption(), _ => IsEditable && Protection != VmProtection.None);
        AddKeyProtectorCommand = new DelegateCommand(_ => CreateKeyProtector = true, _ => IsEditable && CanAddKeyProtector);
    }

    /// <inheritdoc />
    public override string Title => "Access Control";

    /// <inheritdoc />
    public override string Glyph => "\uE72E";

    /// <inheritdoc />
    public override string Summary => VmProtectionRules.Text(Protection);

    /// <inheritdoc />
    public override int SortRank => 5;

    /// <inheritdoc />
    protected override bool LockedWhileRunning => true;

    /// <summary>Makes the virtual machine encrypted, as the VMware "Encrypt..." button does: key protector, TPM and state encryption.</summary>
    public DelegateCommand EncryptCommand { get; }

    /// <summary>Turns off shielding, the TPM and the state encryption. The key protector stays.</summary>
    public DelegateCommand RemoveEncryptionCommand { get; }

    /// <summary>Adds a new local key protector when the dialog applies the changes.</summary>
    public DelegateCommand AddKeyProtectorCommand { get; }

    /// <summary>True when the virtual TPM is on.</summary>
    public bool TpmEnabled
    {
        get => _tpmEnabled;
        set
        {
            if (Edit(ref _tpmEnabled, value) && value)
            {
                EnsureKeyProtector();
            }

            OnStateChanged();
        }
    }

    /// <summary>True when the saved state and the live migration traffic are encrypted.</summary>
    public bool EncryptStateAndMigration
    {
        get => _encrypt;
        set
        {
            Edit(ref _encrypt, value);
            OnStateChanged();
        }
    }

    /// <summary>
    /// True when the virtual machine is shielded. VMware calls this "Enable restrictions".
    /// Shielding needs the TPM and the state encryption, so the page turns them on too.
    /// </summary>
    public bool Shielded
    {
        get => _shielded;
        set
        {
            if (Edit(ref _shielded, value) && value)
            {
                TpmEnabled = true;
                EncryptStateAndMigration = true;
            }

            OnStateChanged();
        }
    }

    /// <summary>True when the dialog adds a new local key protector when it applies the changes.</summary>
    public bool CreateKeyProtector
    {
        get => _createKeyProtector;
        private set
        {
            Edit(ref _createKeyProtector, value);
            OnStateChanged();
        }
    }

    /// <summary>True when the TPM and the state encryption check boxes can change. Shielding keeps them on.</summary>
    public bool CanEditEncryptionParts => IsEditable && !Shielded;

    /// <summary>True when the virtual machine has a key protector now, or gets one when the dialog applies the changes.</summary>
    public bool HasKeyProtector => Original.Security.KeyProtector.Exists || CreateKeyProtector;

    /// <summary>True when the user can ask for a new key protector: there is none and the host can make one.</summary>
    public bool CanAddKeyProtector => !HasKeyProtector && Original.Security.CanCreateKeyProtector;

    /// <summary>The protection level that the current values give.</summary>
    public VmProtection Protection => VmProtectionRules.From(TpmEnabled, EncryptStateAndMigration, Shielded);

    /// <summary>The encryption state, as on the VMware page, for example "Encrypted".</summary>
    public string EncryptionText => VmProtectionRules.Text(Protection);

    /// <summary>The key protector text, for example "Local key protector (owner: UntrustedGuardian)".</summary>
    public string KeyProtectorText => CreateKeyProtector && !Original.Security.KeyProtector.Exists
        ? "A new local key protector is added when you click OK or Apply."
        : Original.Security.KeyProtector.Describe();

    /// <summary>The HGS client state of the host.</summary>
    public string HostText => Original.Security.Host.Describe();

    /// <summary>A warning when shielding is on but secure boot is off. Empty when there is no warning.</summary>
    public string ShieldingWarning => Shielded && !Original.Firmware.SecureBoot
        ? "Shielding needs secure boot. Turn on secure boot on the Firmware page."
        : string.Empty;

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder) =>
        builder.Security = Original.Security with
        {
            TpmEnabled = TpmEnabled,
            EncryptStateAndMigration = EncryptStateAndMigration,
            Shielded = Shielded,
            CreateLocalKeyProtector = CreateKeyProtector && !Original.Security.KeyProtector.Exists,
        };

    /// <inheritdoc />
    protected override string? Validate() =>
        (TpmEnabled || Shielded) && !HasKeyProtector
            ? "The TPM and shielding need a key protector, and this host cannot make one. On the host, run Set-VMKeyProtector."
            : null;

    /// <summary>
    /// Turns on the key protector, the TPM and the state encryption.
    /// </summary>
    private void Encrypt()
    {
        EnsureKeyProtector();
        TpmEnabled = true;
        EncryptStateAndMigration = true;
    }

    /// <summary>
    /// Turns off shielding, the TPM and the state encryption.
    /// </summary>
    private void RemoveEncryption()
    {
        Shielded = false;
        TpmEnabled = false;
        EncryptStateAndMigration = false;
    }

    /// <summary>
    /// Asks for a new local key protector when the virtual machine has none and the host can make one.
    /// Hyper-V Manager does the same when the user turns on the TPM.
    /// </summary>
    private void EnsureKeyProtector()
    {
        if (CanAddKeyProtector)
        {
            CreateKeyProtector = true;
        }
    }

    /// <summary>
    /// Sends the change events of the calculated properties and updates the commands.
    /// </summary>
    private void OnStateChanged()
    {
        OnPropertyChanged(nameof(CanEditEncryptionParts));
        OnPropertyChanged(nameof(HasKeyProtector));
        OnPropertyChanged(nameof(CanAddKeyProtector));
        OnPropertyChanged(nameof(Protection));
        OnPropertyChanged(nameof(EncryptionText));
        OnPropertyChanged(nameof(KeyProtectorText));
        OnPropertyChanged(nameof(ShieldingWarning));
        EncryptCommand.RaiseCanExecuteChanged();
        RemoveEncryptionCommand.RaiseCanExecuteChanged();
        AddKeyProtectorCommand.RaiseCanExecuteChanged();
    }
}
