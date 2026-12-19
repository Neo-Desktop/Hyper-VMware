using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using HyperVmware.Networking;
using HyperVmware.Networking.Dhcp;

namespace HyperVmware.ViewModels.Network;

/// <summary>
/// One switch in the network editor: a row in the network list and the data of the details panel.
/// The view model keeps the edits until the user applies them.
/// </summary>
public sealed class SwitchItemViewModel : ObservableObject
{
    /// <summary>The properties that the list columns and the status show. They change after each edit.</summary>
    private static readonly string[] SummaryProperties =
    {
        nameof(TypeText), nameof(ExternalConnectionText), nameof(HostConnectionText), nameof(SubnetText),
        nameof(StatusText), nameof(IsDirty), nameof(HostAdapterName), nameof(HasHostAdapter),
        nameof(IsExternal), nameof(IsNat), nameof(IsInternal), nameof(IsPrivate),
        nameof(CanEditHostConnection), nameof(CanEditSubnet), nameof(PortForwardSummary),
        nameof(DhcpText), nameof(CanEditDhcp), nameof(DhcpHint), nameof(ShowTeam), nameof(CanEditTeaming),
        nameof(CanEditTeamMembers), nameof(TeamingHint), nameof(DhcpSummary),
    };

    private readonly NetworkEditorViewModel _owner;
    private string _name;
    private SwitchType _type;
    private PhysicalAdapter? _adapter;
    private bool _allowManagementOS;
    private bool _vlanEnabled;
    private string _vlanIdText;
    private string _subnetAddressText;
    private string _subnetMaskText;
    private string _notes;
    private bool _iovEnabled;
    private BandwidthMode _bandwidthMode;
    private bool _embeddedTeaming;
    private TeamLoadBalancing _loadBalancing;
    private bool _dhcpEnabled;
    private DhcpScopeSettings? _dhcp;
    private SwitchExtensionItemViewModel? _selectedExtension;

    /// <summary>
    /// Makes the view model for a switch.
    /// </summary>
    /// <param name="owner">The editor that holds the switch.</param>
    /// <param name="model">The switch as the host has it. For a new switch, the start values.</param>
    public SwitchItemViewModel(NetworkEditorViewModel owner, VirtualSwitch model)
    {
        _owner = owner;
        Original = model;
        _name = model.Name;
        _type = model.Type;
        _adapter = owner.FindAdapter(model.ExternalAdapterId);
        _allowManagementOS = model.AllowManagementOS;
        _vlanEnabled = model.ManagementVlanId is not null;
        _vlanIdText = model.ManagementVlanId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        _subnetAddressText = model.Subnet?.AddressText ?? string.Empty;
        _subnetMaskText = model.Subnet?.MaskText ?? string.Empty;
        _notes = model.Notes;
        _iovEnabled = model.IovEnabled;
        _bandwidthMode = model.BandwidthMode;
        _embeddedTeaming = model.EmbeddedTeaming;
        _loadBalancing = model.LoadBalancing;
        _dhcpEnabled = model.Dhcp is not null;
        _dhcp = model.Dhcp;

        TeamMembers = new ObservableCollection<TeamMemberViewModel>(
            owner.Adapters
                .Where(a => !a.IsWireless)
                .Select(a => new TeamMemberViewModel(a, model.TeamAdapterIds.Contains(a.Id, StringComparer.OrdinalIgnoreCase), RaiseSummary)));
        Extensions = new ObservableCollection<SwitchExtensionItemViewModel>(
            model.Extensions.Select(e => new SwitchExtensionItemViewModel(e, RaiseSummary)));
        MoveExtensionUpCommand = new RelayCommand(_ => MoveExtension(-1), _ => IsEditable && CanMoveExtension(-1));
        MoveExtensionDownCommand = new RelayCommand(_ => MoveExtension(1), _ => IsEditable && CanMoveExtension(1));

        PortForwards = new ObservableCollection<PortForwardItemViewModel>(
            model.PortForwards.Select(r => new PortForwardItemViewModel(r)));
        PortForwards.CollectionChanged += OnPortForwardsChanged;
        foreach (PortForwardItemViewModel row in PortForwards)
        {
            row.PropertyChanged += OnRowChanged;
        }
    }

    /// <summary>The switch as the host has it. For a new switch, the start values.</summary>
    public VirtualSwitch Original { get; }

    /// <summary>The load balancing algorithms of a SET team.</summary>
    public static IReadOnlyList<TeamLoadBalancing> LoadBalancingModes { get; } = Enum.GetValues<TeamLoadBalancing>();

    /// <summary>The wired physical adapters, with a check box for the SET team. Wi-Fi adapters cannot be in a team.</summary>
    public ObservableCollection<TeamMemberViewModel> TeamMembers { get; }

    /// <summary>The extensions of the switch, in their order.</summary>
    public ObservableCollection<SwitchExtensionItemViewModel> Extensions { get; }

    /// <summary>The selected extension in the extension list.</summary>
    public SwitchExtensionItemViewModel? SelectedExtension
    {
        get => _selectedExtension;
        set => SetProperty(ref _selectedExtension, value);
    }

    /// <summary>Moves the selected extension one place up.</summary>
    public RelayCommand MoveExtensionUpCommand { get; }

    /// <summary>Moves the selected extension one place down.</summary>
    public RelayCommand MoveExtensionDownCommand { get; }

    /// <summary>The text under the extension list.</summary>
    public string ExtensionsHint => !_owner.Capabilities.Extensions
        ? "The host does not show switch extensions."
        : IsNew
            ? "Windows binds the installed extensions when it makes the switch. Apply, then change them."
            : "The switch applies the extensions from the top to the bottom. Only one forwarding extension can be on.";

    /// <summary>
    /// True for a SET team: the switch connects to more than one physical adapter.
    /// You can set it only when you make the switch, and only on a host that supports SET.
    /// </summary>
    public bool EmbeddedTeaming
    {
        get => _embeddedTeaming;
        set => Edit(ref _embeddedTeaming, value);
    }

    /// <summary>True when the user can turn SET on or off: a new bridged switch on a host that supports SET.</summary>
    public bool CanEditTeaming => IsEditable && IsNew && _type == SwitchType.External && _owner.Capabilities.EmbeddedTeaming;

    /// <summary>True when the details show the team members.</summary>
    public bool ShowTeam => _type == SwitchType.External && _embeddedTeaming;

    /// <summary>True when the user can change the team members and the load balancing.</summary>
    public bool CanEditTeamMembers => IsEditable && ShowTeam;

    /// <summary>The reason why the team check box is off, or the rule of the team.</summary>
    public string TeamingHint => !_owner.Capabilities.EmbeddedTeaming
        ? "This host does not support Switch Embedded Teaming. It needs Windows Server 2016 or later."
        : IsNew
            ? "A team uses up to 8 wired adapters. You can turn teaming on only when you make the switch."
            : "You can add and remove team members. You can turn teaming on or off only when you make the switch.";

    /// <summary>The load balancing algorithm of the team.</summary>
    public TeamLoadBalancing LoadBalancing
    {
        get => _loadBalancing;
        set => Edit(ref _loadBalancing, value);
    }

    /// <summary>True when the built-in DHCP service gives addresses on this network.</summary>
    public bool DhcpEnabled
    {
        get => _dhcpEnabled;
        set => Edit(ref _dhcpEnabled, value);
    }

    /// <summary>True when the user can turn DHCP on: a NAT or host-only switch, and a host that can run the DHCP service.</summary>
    public bool CanEditDhcp => IsEditable && _type is SwitchType.Nat or SwitchType.Internal && _owner.Capabilities.Dhcp;

    /// <summary>The reason why DHCP is not available, or the range that the service gives.</summary>
    public string DhcpHint
    {
        get
        {
            if (IsReadOnly)
            {
                return "Windows gives DHCP on the Default Switch.";
            }

            if (_type is not (SwitchType.Nat or SwitchType.Internal))
            {
                return "DHCP is available for NAT and host-only networks. A bridged network uses the DHCP server of the physical network.";
            }

            return _owner.Capabilities.DhcpUnavailableReason ?? DhcpSummary;
        }
    }

    /// <summary>The range and the lease time that the DHCP service gives, or a note when DHCP is off.</summary>
    public string DhcpSummary
    {
        get
        {
            if (!_dhcpEnabled)
            {
                return "DHCP is off. Give the virtual machines static addresses in the subnet.";
            }

            DhcpScopeSettings? settings = CurrentDhcp();
            return settings is null
                ? "Type the host IP address and the subnet mask. The DHCP service uses them."
                : $"Addresses {Ipv4Subnet.FormatAddress(settings.RangeStart)} to {Ipv4Subnet.FormatAddress(settings.RangeEnd)}, "
                  + $"lease {settings.DefaultLeaseSeconds / 60} minutes.";
        }
    }

    /// <summary>The bandwidth modes that the user can select.</summary>
    public static IReadOnlyList<BandwidthMode> BandwidthModes { get; } = Enum.GetValues<BandwidthMode>();

    /// <summary>The physical adapters that the user can select for an external switch.</summary>
    public IReadOnlyList<PhysicalAdapter> Adapters => _owner.Adapters;

    /// <summary>The NAT port forwarding rules.</summary>
    public ObservableCollection<PortForwardItemViewModel> PortForwards { get; }

    /// <summary>True when the switch does not exist on the host yet.</summary>
    public bool IsNew => Original.IsNew;

    /// <summary>True when the switch is the Windows Default Switch. The user cannot change it.</summary>
    public bool IsReadOnly => Original.IsDefaultSwitch;

    /// <summary>True when the user can change the settings of the switch.</summary>
    public bool IsEditable => !IsReadOnly;

    /// <summary>True when the user can set SR-IOV and the bandwidth mode. Hyper-V accepts them only for a new switch.</summary>
    public bool CanEditCreationSettings => IsNew;

    /// <summary>The switch name.</summary>
    public string Name
    {
        get => _name;
        set => Edit(ref _name, value ?? string.Empty);
    }

    /// <summary>The switch type.</summary>
    public SwitchType Type
    {
        get => _type;
        set
        {
            if (Edit(ref _type, value) && value == SwitchType.Nat && string.IsNullOrWhiteSpace(_subnetAddressText))
            {
                // VMware gives a new NAT network a free subnet. Do the same.
                if (_owner.SuggestSubnet(this) is { } suggested)
                {
                    SubnetAddressText = suggested.AddressText;
                    SubnetMaskText = suggested.MaskText;
                }
            }
        }
    }

    /// <summary>True for the External (VMware "Bridged") type. The view binds a radio button to it.</summary>
    public bool IsExternal
    {
        get => _type == SwitchType.External;
        set => SelectType(value, SwitchType.External);
    }

    /// <summary>True for the NAT type. The view binds a radio button to it.</summary>
    public bool IsNat
    {
        get => _type == SwitchType.Nat;
        set => SelectType(value, SwitchType.Nat);
    }

    /// <summary>True for the Internal (VMware "Host-only") type. The view binds a radio button to it.</summary>
    public bool IsInternal
    {
        get => _type == SwitchType.Internal;
        set => SelectType(value, SwitchType.Internal);
    }

    /// <summary>True for the Private type. The view binds a radio button to it.</summary>
    public bool IsPrivate
    {
        get => _type == SwitchType.Private;
        set => SelectType(value, SwitchType.Private);
    }

    /// <summary>The physical adapter of an external switch.</summary>
    public PhysicalAdapter? Adapter
    {
        get => _adapter;
        set => Edit(ref _adapter, value);
    }

    /// <summary>
    /// The "Allow the host to share this adapter" setting. The user can change it only for an external switch.
    /// </summary>
    public bool AllowManagementOS
    {
        get => HasHostAdapter;
        set => Edit(ref _allowManagementOS, value);
    }

    /// <summary>True when the user can change <see cref="AllowManagementOS"/>.</summary>
    public bool CanEditHostConnection => IsEditable && _type == SwitchType.External;

    /// <summary>True when the host has a virtual adapter on the switch.</summary>
    public bool HasHostAdapter => ToDraft().HasHostAdapter;

    /// <summary>The name of the host virtual adapter, or a dash when there is none.</summary>
    public string HostAdapterName => HasHostAdapter ? $"vEthernet ({_name})" : "-";

    /// <summary>True when the host adapter uses a VLAN.</summary>
    public bool VlanEnabled
    {
        get => _vlanEnabled;
        set => Edit(ref _vlanEnabled, value);
    }

    /// <summary>The VLAN ID text of the host adapter.</summary>
    public string VlanIdText
    {
        get => _vlanIdText;
        set => Edit(ref _vlanIdText, value?.Trim() ?? string.Empty);
    }

    /// <summary>True when the user can set the host address. Only switches with a host adapter have one.</summary>
    public bool CanEditSubnet => IsEditable && HasHostAdapter;

    /// <summary>The host address text (for NAT, the gateway), for example "192.168.100.1".</summary>
    public string SubnetAddressText
    {
        get => _subnetAddressText;
        set => Edit(ref _subnetAddressText, value?.Trim() ?? string.Empty);
    }

    /// <summary>The subnet mask text, for example "255.255.255.0".</summary>
    public string SubnetMaskText
    {
        get => _subnetMaskText;
        set => Edit(ref _subnetMaskText, value?.Trim() ?? string.Empty);
    }

    /// <summary>The notes text.</summary>
    public string Notes
    {
        get => _notes;
        set => Edit(ref _notes, value ?? string.Empty);
    }

    /// <summary>True when SR-IOV is on.</summary>
    public bool IovEnabled
    {
        get => _iovEnabled;
        set => Edit(ref _iovEnabled, value);
    }

    /// <summary>The bandwidth reservation mode.</summary>
    public BandwidthMode BandwidthMode
    {
        get => _bandwidthMode;
        set => Edit(ref _bandwidthMode, value);
    }

    /// <summary>The type text for the network list, with the VMware name first.</summary>
    public string TypeText => _type switch
    {
        SwitchType.External => "Bridged (External)",
        SwitchType.Nat => "NAT",
        SwitchType.Internal => "Host-only (Internal)",
        _ => "Private",
    };

    /// <summary>The "External Connection" column: the physical adapter, "NAT" or a dash.</summary>
    public string ExternalConnectionText => _type switch
    {
        SwitchType.External => _adapter?.Name ?? Original.ExternalAdapterName ?? "(not selected)",
        SwitchType.Nat => "NAT",
        _ when IsReadOnly => "NAT (Windows)",
        _ => "-",
    };

    /// <summary>The "Host Connection" column.</summary>
    public string HostConnectionText => HasHostAdapter ? "Connected" : "-";

    /// <summary>The "DHCP" column: the Default Switch gets DHCP from Windows, the other networks from the built-in service.</summary>
    public string DhcpText => IsReadOnly
        ? "Enabled (Windows)"
        : _dhcpEnabled && _type is SwitchType.Nat or SwitchType.Internal ? "Enabled" : "-";

    /// <summary>The "Subnet Address" column, for example "192.168.100.0/24".</summary>
    public string SubnetText =>
        HasHostAdapter && Ipv4Subnet.TryParse(_subnetAddressText, _subnetMaskText, out Ipv4Subnet subnet) ? subnet.NetworkText : "-";

    /// <summary>The number of port forwarding rules, as text for the NAT section.</summary>
    public string PortForwardSummary => PortForwards.Count switch
    {
        0 => "No port forwarding rules.",
        1 => "1 port forwarding rule.",
        int n => $"{n} port forwarding rules.",
    };

    /// <summary>"New", "Changed" or empty. The list shows it in the status column.</summary>
    public string StatusText => IsNew ? "New" : IsDirty ? "Changed" : string.Empty;

    /// <summary>True when the switch is new or has edits that are not applied.</summary>
    public bool IsDirty
    {
        get
        {
            if (IsNew)
            {
                return true;
            }

            VirtualSwitch model = ToModel(out IReadOnlyList<string> errors);
            return errors.Count > 0 || SwitchDiff.Compare(Original, model) != SwitchChanges.None;
        }
    }

    /// <summary>
    /// Makes the switch configuration from the edits. Text that is not correct gives a problem in
    /// <paramref name="errors"/>; the result then has the old value for that part.
    /// </summary>
    /// <param name="errors">The problems in the text fields.</param>
    /// <returns>The configuration that the user wants.</returns>
    public VirtualSwitch ToModel(out IReadOnlyList<string> errors)
    {
        var problems = new List<string>();
        string label = string.IsNullOrWhiteSpace(_name) ? "The new switch" : $"Switch \"{_name.Trim()}\"";
        VirtualSwitch draft = ToDraft();

        Ipv4Subnet? subnet = null;
        if (draft.HasHostAdapter && (_subnetAddressText.Length > 0 || _subnetMaskText.Length > 0))
        {
            if (Ipv4Subnet.TryParse(_subnetAddressText, _subnetMaskText, out Ipv4Subnet parsed))
            {
                subnet = parsed;
            }
            else
            {
                problems.Add($"{label}: type a correct IPv4 address and subnet mask, for example 192.168.100.1 and 255.255.255.0.");
            }
        }

        int? vlan = null;
        if (draft.HasHostAdapter && _vlanEnabled)
        {
            if (int.TryParse(_vlanIdText, NumberStyles.None, CultureInfo.InvariantCulture, out int value))
            {
                vlan = value;
            }
            else
            {
                problems.Add($"{label}: type a VLAN ID from {SwitchValidator.MinVlanId} to {SwitchValidator.MaxVlanId}.");
            }
        }

        DhcpScopeSettings? dhcp = null;
        if (_dhcpEnabled && draft.SupportsDhcp)
        {
            if (subnet is { } server)
            {
                dhcp = _dhcp ?? DhcpScopeSettings.DefaultFor(server, _type == SwitchType.Nat);
            }
            else if (problems.Count == 0)
            {
                problems.Add($"{label}: the DHCP service needs a host IP address and a subnet mask.");
            }
        }

        errors = problems;
        return draft with
        {
            Subnet = subnet,
            ManagementVlanId = vlan,
            PortForwards = _type == SwitchType.Nat ? PortForwards.Select(r => r.ToModel()).ToList() : Array.Empty<PortForward>(),
            Dhcp = dhcp,
        };
    }

    /// <summary>
    /// Gives the DHCP settings that the DHCP Settings dialog starts with: the edited settings, or the defaults for the subnet.
    /// </summary>
    /// <param name="subnet">The subnet of the host adapter, when the fields have a correct one.</param>
    /// <returns>The settings, or null when the subnet is not correct.</returns>
    public DhcpScopeSettings? SettingsForDhcpDialog(out Ipv4Subnet? subnet)
    {
        subnet = Ipv4Subnet.TryParse(_subnetAddressText, _subnetMaskText, out Ipv4Subnet parsed) ? parsed : null;
        return subnet is null ? null : _dhcp ?? DhcpScopeSettings.DefaultFor(parsed, _type == SwitchType.Nat);
    }

    /// <summary>
    /// Sets the DHCP settings from the DHCP Settings dialog, and turns DHCP on.
    /// </summary>
    /// <param name="settings">The settings.</param>
    public void ApplyDhcpSettings(DhcpScopeSettings settings)
    {
        _dhcp = settings;
        if (!Edit(ref _dhcpEnabled, true, nameof(DhcpEnabled)))
        {
            RaiseSummary();
        }
    }

    /// <summary>
    /// Replaces the port forwarding rules. The NAT settings dialog calls this when the user clicks OK.
    /// </summary>
    /// <param name="rules">The new rules.</param>
    public void ReplacePortForwards(IEnumerable<PortForward> rules)
    {
        // Clear sends a reset event without the old rows, so release them here.
        foreach (PortForwardItemViewModel row in PortForwards)
        {
            row.PropertyChanged -= OnRowChanged;
        }

        PortForwards.Clear();
        foreach (PortForward rule in rules)
        {
            PortForwards.Add(new PortForwardItemViewModel(rule));
        }
    }

    /// <summary>
    /// Makes the configuration from the fields that do not need parsing.
    /// </summary>
    /// <returns>The configuration without the subnet, the VLAN and the rules.</returns>
    private VirtualSwitch ToDraft() => Original with
    {
        Name = _name.Trim(),
        Type = _type,
        ExternalAdapterId = _type == SwitchType.External ? _adapter?.Id : null,
        ExternalAdapterName = _type == SwitchType.External ? _adapter?.Name : null,
        AllowManagementOS = _allowManagementOS,
        NatName = _type == SwitchType.Nat ? Original.NatName ?? _name.Trim() : null,
        Notes = _notes,
        IovEnabled = _iovEnabled,
        BandwidthMode = _bandwidthMode,
        EmbeddedTeaming = _type == SwitchType.External && _embeddedTeaming,
        TeamAdapterIds = _type == SwitchType.External && _embeddedTeaming
            ? TeamMembers.Where(m => m.IsMember && !string.Equals(m.Adapter.Id, _adapter?.Id, StringComparison.OrdinalIgnoreCase))
                .Select(m => m.Adapter.Id)
                .ToList()
            : Array.Empty<string>(),
        LoadBalancing = _loadBalancing,
        Extensions = Extensions.Select(e => e.ToModel()).ToList(),
        Dhcp = null,
        Subnet = null,
        ManagementVlanId = null,
        PortForwards = Array.Empty<PortForward>(),
    };

    /// <summary>
    /// Gives the DHCP settings that the switch uses now: the edited settings, or the defaults for the subnet.
    /// </summary>
    /// <returns>The settings, or null when the subnet is not correct.</returns>
    private DhcpScopeSettings? CurrentDhcp() => SettingsForDhcpDialog(out _);

    /// <summary>
    /// Gives true when the selected extension can move by one place.
    /// </summary>
    /// <param name="step">-1 for up, 1 for down.</param>
    /// <returns>True when the new place is in the list.</returns>
    private bool CanMoveExtension(int step)
    {
        int index = _selectedExtension is null ? -1 : Extensions.IndexOf(_selectedExtension);
        return index >= 0 && index + step >= 0 && index + step < Extensions.Count;
    }

    /// <summary>
    /// Moves the selected extension by one place.
    /// </summary>
    /// <param name="step">-1 for up, 1 for down.</param>
    private void MoveExtension(int step)
    {
        if (!CanMoveExtension(step))
        {
            return;
        }

        int index = Extensions.IndexOf(_selectedExtension!);
        Extensions.Move(index, index + step);
        RaiseSummary();
    }

    /// <summary>
    /// Selects a type from a radio button. A radio button sends false for the old choice; the method ignores it.
    /// </summary>
    /// <param name="selected">The value from the radio button.</param>
    /// <param name="type">The type of the radio button.</param>
    private void SelectType(bool selected, SwitchType type)
    {
        if (selected)
        {
            Type = type;
        }
    }

    /// <summary>
    /// Sets a field, then sends change events for the list columns and the status.
    /// </summary>
    /// <typeparam name="T">The field type.</typeparam>
    /// <param name="field">The field.</param>
    /// <param name="value">The new value.</param>
    /// <param name="propertyName">The property name. The compiler supplies it.</param>
    /// <returns>True when the value changed.</returns>
    private bool Edit<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (!SetProperty(ref field, value, propertyName))
        {
            return false;
        }

        RaiseSummary();
        return true;
    }

    /// <summary>
    /// Sends change events for the computed properties.
    /// </summary>
    private void RaiseSummary()
    {
        foreach (string name in SummaryProperties)
        {
            OnPropertyChanged(name);
        }

        _owner.OnSwitchEdited();
    }

    /// <summary>
    /// Follows the rows of the port forwarding table, so that an edit in a row updates the status.
    /// </summary>
    /// <param name="sender">The collection.</param>
    /// <param name="e">The added and removed rows.</param>
    private void OnPortForwardsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (PortForwardItemViewModel row in e.OldItems?.OfType<PortForwardItemViewModel>() ?? [])
        {
            row.PropertyChanged -= OnRowChanged;
        }

        foreach (PortForwardItemViewModel row in e.NewItems?.OfType<PortForwardItemViewModel>() ?? [])
        {
            row.PropertyChanged += OnRowChanged;
        }

        RaiseSummary();
    }

    /// <summary>
    /// Updates the status when the user edits a port forwarding row.
    /// </summary>
    /// <param name="sender">The row.</param>
    /// <param name="e">Not used.</param>
    private void OnRowChanged(object? sender, PropertyChangedEventArgs e) => RaiseSummary();
}
