using System.Collections.ObjectModel;
using HyperVmware.Networking.FibreChannel;
using HyperVmware.Services;

namespace HyperVmware.ViewModels.Storage;

/// <summary>
/// One host Fibre Channel port in the port list of a virtual SAN, with a check box.
/// </summary>
public sealed class SanPortItemViewModel : ObservableObject
{
    private readonly Action _changed;
    private bool _isSelected;

    /// <summary>
    /// Makes the item.
    /// </summary>
    /// <param name="port">The host port.</param>
    /// <param name="isSelected">True when the SAN uses the port.</param>
    /// <param name="changed">Called after the check box changes.</param>
    public SanPortItemViewModel(HostFcPort port, bool isSelected, Action changed)
    {
        Port = port;
        _isSelected = isSelected;
        _changed = changed;
    }

    /// <summary>The host port.</summary>
    public HostFcPort Port { get; }

    /// <summary>The text of the check box.</summary>
    public string DisplayName => Port.IsOnline ? Port.DisplayName : $"{Port.DisplayName}, not available to Hyper-V";

    /// <summary>The WWNN of the port, with colons.</summary>
    public string NodeText => WorldWideName.Format(Port.NodeName);

    /// <summary>True when the SAN uses the port.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                _changed();
            }
        }
    }
}

/// <summary>
/// One virtual SAN in the list of the Virtual SAN Manager.
/// </summary>
public sealed class VirtualSanItemViewModel : ObservableObject
{
    private readonly VirtualSan? _original;
    private string _name;
    private string _notes;

    /// <summary>
    /// Makes the item.
    /// </summary>
    /// <param name="san">The SAN values.</param>
    /// <param name="ports">The ports of the host.</param>
    /// <param name="isNew">True for a SAN that the user added in this window.</param>
    public VirtualSanItemViewModel(VirtualSan san, IReadOnlyList<HostFcPort> ports, bool isNew)
    {
        _original = isNew ? null : san;
        _name = san.Name;
        _notes = san.Notes;
        var selected = san.PortIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        Ports = ports.Select(p => new SanPortItemViewModel(p, selected.Contains(p.Id), OnPortsChanged)).ToList();
    }

    /// <summary>True for a SAN that the user added in this window. Only a new SAN can get a different name.</summary>
    public bool IsNew => _original is null;

    /// <summary>The name. Hyper-V uses the name as the identifier of the SAN.</summary>
    public string Name
    {
        get => _name;
        set
        {
            if (IsNew && SetProperty(ref _name, value))
            {
                OnPropertyChanged(nameof(Status));
            }
        }
    }

    /// <summary>The notes.</summary>
    public string Notes
    {
        get => _notes;
        set
        {
            if (SetProperty(ref _notes, value))
            {
                OnPropertyChanged(nameof(Status));
            }
        }
    }

    /// <summary>The ports of the host, each with a check box.</summary>
    public IReadOnlyList<SanPortItemViewModel> Ports { get; }

    /// <summary>The number of selected ports, as text for the list.</summary>
    public string PortCountText => Ports.Count(p => p.IsSelected) switch
    {
        0 => "No ports",
        1 => "1 port",
        int n => $"{n} ports",
    };

    /// <summary>"New", "Changed" or an empty text.</summary>
    public string Status => IsNew ? "New" : !ToModel().Equals(_original) ? "Changed" : string.Empty;

    /// <summary>True when the SAN is new or changed.</summary>
    public bool IsDirty => Status.Length > 0;

    /// <summary>
    /// Makes the SAN record from the values of the item.
    /// </summary>
    /// <returns>The SAN.</returns>
    public VirtualSan ToModel() => new(Name.Trim(), Notes, Ports.Where(p => p.IsSelected).Select(p => p.Port.Id).ToList());

    /// <summary>
    /// Sends the change events after a check box changes.
    /// </summary>
    private void OnPortsChanged()
    {
        OnPropertyChanged(nameof(PortCountText));
        OnPropertyChanged(nameof(Status));
    }
}

/// <summary>
/// The view model of the Virtual SAN Manager. It holds the virtual SANs of the host and the world wide name range,
/// and sends the edits to the host when the user clicks Apply or OK.
/// </summary>
public sealed class VirtualSanManagerViewModel : HostToolViewModel
{
    private readonly IVirtualSanService _service;
    private IReadOnlyList<HostFcPort> _ports = Array.Empty<HostFcPort>();
    private FcAddressRange? _range;
    private VirtualSanItemViewModel? _selected;
    private bool _removedAny;
    private string _node = string.Empty;
    private string _minimumPort = string.Empty;
    private string _maximumPort = string.Empty;

    /// <summary>
    /// Makes the view model. Call <see cref="LoadAsync"/> to read the host.
    /// </summary>
    /// <param name="service">The virtual SAN service of the host.</param>
    public VirtualSanManagerViewModel(IVirtualSanService service)
    {
        _service = service;
        AddCommand = new RelayCommand(_ => AddSan(), _ => IsIdle && _ports.Count > 0);
        RemoveCommand = new RelayCommand(_ => RemoveSelected(), _ => IsIdle && SelectedSan is not null);
        RevertCommand = new RelayCommand(async _ => await LoadAsync(), _ => IsIdle);
    }

    /// <inheritdoc />
    public override string HostName => _service.HostDisplayName;

    /// <summary>The virtual SANs, in the order of the list.</summary>
    public ObservableCollection<VirtualSanItemViewModel> Sans { get; } = new();

    /// <summary>The SAN that the details panel shows.</summary>
    public VirtualSanItemViewModel? SelectedSan
    {
        get => _selected;
        set
        {
            if (SetProperty(ref _selected, value))
            {
                OnPropertyChanged(nameof(HasSelection));
            }
        }
    }

    /// <summary>True when a SAN is selected.</summary>
    public bool HasSelection => _selected is not null;

    /// <summary>True when the host has one or more Fibre Channel ports.</summary>
    public bool HasPorts => _ports.Count > 0;

    /// <summary>The WWNN that the host gives to new adapters.</summary>
    public string Node
    {
        get => _node;
        set => SetAndTrack(ref _node, value);
    }

    /// <summary>The lowest WWPN that the host gives to new adapters.</summary>
    public string MinimumPort
    {
        get => _minimumPort;
        set => SetAndTrack(ref _minimumPort, value);
    }

    /// <summary>The highest WWPN that the host gives to new adapters.</summary>
    public string MaximumPort
    {
        get => _maximumPort;
        set => SetAndTrack(ref _maximumPort, value);
    }

    /// <inheritdoc />
    public override bool HasChanges => _removedAny || Sans.Any(s => s.IsDirty) || (_range is not null && EditedRange() != _range);

    /// <summary>Adds a new SAN to the list.</summary>
    public RelayCommand AddCommand { get; }

    /// <summary>Removes the selected SAN from the list.</summary>
    public RelayCommand RemoveCommand { get; }

    /// <summary>Discards the edits and reads the host again.</summary>
    public RelayCommand RevertCommand { get; }

    /// <summary>
    /// Asks the user to confirm an operation. The view sets this. The argument is the question.
    /// When it is null, the window does not ask.
    /// </summary>
    public Func<string, bool>? Confirm { get; set; }

    /// <inheritdoc />
    public override async Task LoadAsync()
    {
        IsBusy = true;
        StatusText = $"Reading the virtual SANs of {HostName}...";
        try
        {
            await _service.ConnectAsync();
            _ports = await _service.GetPortsAsync();
            IReadOnlyList<VirtualSan> sans = await _service.GetSansAsync();
            _range = await _service.GetAddressRangeAsync();

            Sans.Clear();
            foreach (VirtualSan san in sans)
            {
                Sans.Add(Track(new VirtualSanItemViewModel(san, _ports, isNew: false)));
            }

            _removedAny = false;
            Node = WorldWideName.Format(_range.Node);
            MinimumPort = WorldWideName.Format(_range.MinimumPort);
            MaximumPort = WorldWideName.Format(_range.MaximumPort);
            SelectedSan = Sans.FirstOrDefault();
            OnPropertyChanged(nameof(HasPorts));
            ErrorText = null;
            StatusText = _ports.Count == 0
                ? "The host has no Fibre Channel adapter that Hyper-V can use. Install a Fibre Channel HBA with NPIV support to make a virtual SAN."
                : $"{Sans.Count} virtual SANs, {_ports.Count} Fibre Channel ports.";
        }
        catch (HyperVServiceException ex)
        {
            ErrorText = ex.Message;
            StatusText = string.Empty;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <inheritdoc />
    public override async Task<bool> ApplyAsync()
    {
        var edited = Sans.Select(s => s.ToModel()).ToList();
        var errors = VirtualSanValidator.Validate(edited, _ports).ToList();
        FcAddressRange range = EditedRange();
        bool rangeChanged = _range is not null && range != _range;
        if (rangeChanged)
        {
            errors.AddRange(range.Validate());
        }

        if (errors.Count > 0)
        {
            ErrorText = string.Join(Environment.NewLine, errors);
            return false;
        }

        if (!HasChanges)
        {
            return true;
        }

        if (_removedAny && Confirm is { } confirm
            && !confirm("The virtual Fibre Channel adapters that use a removed virtual SAN lose their storage connection. Continue?"))
        {
            return false;
        }

        IsBusy = true;
        StatusText = "Applying the changes...";
        try
        {
            await _service.ApplySansAsync(edited);
            if (rangeChanged)
            {
                await _service.SetAddressRangeAsync(range);
            }
        }
        catch (HyperVServiceException ex)
        {
            ErrorText = ex.Message;
            IsBusy = false;
            await LoadAsync();
            ErrorText = ex.Message;
            return false;
        }

        IsBusy = false;
        await LoadAsync();
        StatusText = "The changes are applied.";
        return true;
    }

    /// <summary>
    /// Sends a change event for <see cref="HostToolViewModel.HasChanges"/> after each change of a SAN item.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>The same item.</returns>
    private VirtualSanItemViewModel Track(VirtualSanItemViewModel item)
    {
        item.PropertyChanged += (_, _) => OnPropertyChanged(nameof(HasChanges));
        return item;
    }

    /// <summary>
    /// Sets a field of the address range and sends the change events.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <param name="value">The new value.</param>
    /// <param name="propertyName">The property name. The compiler supplies it.</param>
    private void SetAndTrack(ref string field, string value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (SetProperty(ref field, value, propertyName))
        {
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    /// <summary>
    /// Makes the address range from the three fields.
    /// </summary>
    /// <returns>The range, normalized.</returns>
    private FcAddressRange EditedRange() => new FcAddressRange(Node.Trim(), MinimumPort.Trim(), MaximumPort.Trim()).Normalized();

    /// <summary>
    /// Adds a new SAN with a free name and no ports, and selects it.
    /// </summary>
    private void AddSan()
    {
        string name = "New Virtual SAN";
        for (int i = 2; Sans.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)); i++)
        {
            name = $"New Virtual SAN {i}";
        }

        var item = new VirtualSanItemViewModel(new VirtualSan(name, string.Empty, Array.Empty<string>()), _ports, isNew: true);
        Sans.Add(Track(item));
        SelectedSan = item;
        OnPropertyChanged(nameof(HasChanges));
    }

    /// <summary>
    /// Removes the selected SAN from the list. The host removes it when the user applies.
    /// </summary>
    private void RemoveSelected()
    {
        if (SelectedSan is not { } san)
        {
            return;
        }

        int index = Sans.IndexOf(san);
        Sans.Remove(san);
        _removedAny |= !san.IsNew;
        OnPropertyChanged(nameof(HasChanges));
        SelectedSan = Sans.Count == 0 ? null : Sans[Math.Min(index, Sans.Count - 1)];
    }
}
