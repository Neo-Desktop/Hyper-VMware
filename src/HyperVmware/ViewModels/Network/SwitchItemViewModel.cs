using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using HyperVmware.Networking;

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

    /// <summary>The "DHCP" column. Hyper-V has no DHCP service. Only the Default Switch gives DHCP.</summary>
    public string DhcpText => IsReadOnly ? "Enabled (Windows)" : "-";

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

        errors = problems;
        return draft with
        {
            Subnet = subnet,
            ManagementVlanId = vlan,
            PortForwards = _type == SwitchType.Nat ? PortForwards.Select(r => r.ToModel()).ToList() : Array.Empty<PortForward>(),
        };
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
        Subnet = null,
        ManagementVlanId = null,
        PortForwards = Array.Empty<PortForward>(),
    };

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
