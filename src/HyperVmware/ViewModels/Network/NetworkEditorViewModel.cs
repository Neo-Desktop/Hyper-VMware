using System.Collections.ObjectModel;
using HyperVmware.Networking;
using HyperVmware.Services;

namespace HyperVmware.ViewModels.Network;

/// <summary>
/// The view model of the Virtual Network Editor. It holds the switch list and the edits, and sends the
/// edits to the host when the user clicks Apply or OK.
/// </summary>
public sealed class NetworkEditorViewModel : ObservableObject
{
    private readonly INetworkService _service;
    private readonly List<SwitchItemViewModel> _removed = new();
    private IReadOnlyList<PhysicalAdapter> _adapters = Array.Empty<PhysicalAdapter>();
    private NetworkCapabilities _capabilities = new(false, false, "The editor is not connected to the host.");
    private SwitchItemViewModel? _selectedSwitch;
    private string? _errorText;
    private string _statusText = string.Empty;
    private bool _isBusy;

    /// <summary>
    /// Makes the view model. Call <see cref="LoadAsync"/> to read the switches.
    /// </summary>
    /// <param name="service">The network service of the host.</param>
    public NetworkEditorViewModel(INetworkService service)
    {
        _service = service;
        AddCommand = new RelayCommand(_ => AddSwitch(), _ => !IsBusy);
        RemoveCommand = new RelayCommand(_ => RemoveSelected(), _ => !IsBusy && SelectedSwitch is { IsReadOnly: false });
        RevertCommand = new RelayCommand(async _ => await LoadAsync(), _ => !IsBusy);
    }

    /// <summary>The host display name, for the window title.</summary>
    public string HostName => _service.HostDisplayName;

    /// <summary>The network service of the host. The MAC Address Range and DHCP Settings dialogs use it.</summary>
    public INetworkService Service => _service;

    /// <summary>The network features of the host.</summary>
    public NetworkCapabilities Capabilities
    {
        get => _capabilities;
        private set => SetProperty(ref _capabilities, value);
    }

    /// <summary>The switches, in the order of the list.</summary>
    public ObservableCollection<SwitchItemViewModel> Switches { get; } = new();

    /// <summary>The physical adapters of the host.</summary>
    public IReadOnlyList<PhysicalAdapter> Adapters
    {
        get => _adapters;
        private set => SetProperty(ref _adapters, value);
    }

    /// <summary>The switch that the details panel shows.</summary>
    public SwitchItemViewModel? SelectedSwitch
    {
        get => _selectedSwitch;
        set
        {
            if (SetProperty(ref _selectedSwitch, value))
            {
                OnPropertyChanged(nameof(HasSelection));
            }
        }
    }

    /// <summary>True when a switch is selected.</summary>
    public bool HasSelection => _selectedSwitch is not null;

    /// <summary>The last error text. Null when there is no error.</summary>
    public string? ErrorText
    {
        get => _errorText;
        private set
        {
            if (SetProperty(ref _errorText, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    /// <summary>True when <see cref="ErrorText"/> has a value.</summary>
    public bool HasError => !string.IsNullOrEmpty(_errorText);

    /// <summary>The status text at the bottom of the window.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>True while the editor reads or writes the host.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
            }
        }
    }

    /// <summary>True while the editor does not read or write the host.</summary>
    public bool IsIdle => !_isBusy;

    /// <summary>True when there are edits that are not applied.</summary>
    public bool HasChanges => _removed.Count > 0 || Switches.Any(s => s.IsDirty);

    /// <summary>Adds a new switch to the list.</summary>
    public RelayCommand AddCommand { get; }

    /// <summary>Removes the selected switch from the list.</summary>
    public RelayCommand RemoveCommand { get; }

    /// <summary>Discards the edits and reads the switches again.</summary>
    public RelayCommand RevertCommand { get; }

    /// <summary>
    /// Asks the user to confirm an operation. The view sets this. The argument is the question.
    /// When it is null, the editor does not ask.
    /// </summary>
    public Func<string, bool>? Confirm { get; set; }

    /// <summary>
    /// Connects to the host and reads the switches and the adapters. Edits that are not applied are discarded.
    /// </summary>
    /// <returns>A task that completes when the list is read.</returns>
    public async Task LoadAsync()
    {
        IsBusy = true;
        StatusText = $"Reading the virtual networks of {HostName}...";
        try
        {
            await _service.ConnectAsync();
            Capabilities = await _service.GetCapabilitiesAsync();
            Adapters = await _service.GetPhysicalAdaptersAsync();
            IReadOnlyList<VirtualSwitch> list = await _service.GetSwitchesAsync();

            string? selectedId = SelectedSwitch?.Original.Id;
            _removed.Clear();
            Switches.Clear();
            foreach (VirtualSwitch model in list)
            {
                Switches.Add(new SwitchItemViewModel(this, model));
            }

            SelectedSwitch = Switches.FirstOrDefault(s => s.Original.Id == selectedId) ?? Switches.FirstOrDefault();
            ErrorText = null;
            StatusText = $"{Switches.Count} virtual networks on {HostName}.";
        }
        catch (HyperVServiceException ex)
        {
            ErrorText = ex.Message;
            StatusText = "The read failed.";
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    /// <summary>
    /// Checks the edits and sends them to the host: first the removals, then the new switches, then the changes.
    /// The method reads the switches again at the end, also after a failure.
    /// </summary>
    /// <returns>True when all the edits are applied.</returns>
    public async Task<bool> ApplyAsync()
    {
        IReadOnlyList<string> problems = Validate(out List<(SwitchItemViewModel Item, VirtualSwitch Model)> models);
        if (problems.Count > 0)
        {
            ErrorText = string.Join(Environment.NewLine, problems);
            return false;
        }

        if (_removed.Count > 0 && Confirm is not null)
        {
            string names = string.Join(", ", _removed.Select(s => $"\"{s.Original.Name}\""));
            if (!Confirm($"Remove {names}? Virtual machines that use the switch lose their network connection."))
            {
                return false;
            }
        }

        IsBusy = true;
        ErrorText = null;
        bool ok = true;
        try
        {
            foreach (SwitchItemViewModel item in _removed)
            {
                StatusText = $"Removing \"{item.Original.Name}\"...";
                await _service.RemoveSwitchAsync(item.Original);
            }

            foreach ((SwitchItemViewModel item, VirtualSwitch model) in models.Where(m => m.Item.IsNew))
            {
                StatusText = $"Making \"{model.Name}\"...";
                await _service.CreateSwitchAsync(model);
            }

            foreach ((SwitchItemViewModel item, VirtualSwitch model) in models.Where(m => !m.Item.IsNew))
            {
                if (SwitchDiff.Compare(item.Original, model) != SwitchChanges.None)
                {
                    StatusText = $"Changing \"{item.Original.Name}\"...";
                    await _service.UpdateSwitchAsync(item.Original, model);
                }
            }
        }
        catch (HyperVServiceException ex)
        {
            ok = false;
            ErrorText = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }

        string? error = ErrorText;
        await LoadAsync();
        if (!ok)
        {
            // LoadAsync clears the error. Show the apply error, which is more important.
            ErrorText = error;
            StatusText = "Some changes were not applied. The list shows the host as it is now.";
        }
        else
        {
            StatusText = $"Changes applied. {Switches.Count} virtual networks on {HostName}.";
        }

        return ok;
    }

    /// <summary>
    /// Finds a physical adapter by identifier.
    /// </summary>
    /// <param name="id">The adapter identifier, or null.</param>
    /// <returns>The adapter, or null when it is not found.</returns>
    public PhysicalAdapter? FindAdapter(string? id) =>
        id is null ? null : _adapters.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Gives a free subnet for a switch. The subnets of all other switches with a host adapter are in use.
    /// </summary>
    /// <param name="forSwitch">The switch that gets the subnet.</param>
    /// <returns>The free subnet, or null.</returns>
    public Ipv4Subnet? SuggestSubnet(SwitchItemViewModel forSwitch)
    {
        var used = new List<Ipv4Subnet>();
        foreach (SwitchItemViewModel item in Switches)
        {
            if (!ReferenceEquals(item, forSwitch) && item.ToModel(out _).Subnet is { } subnet)
            {
                used.Add(subnet);
            }
        }

        return SubnetPlanner.SuggestFree(used);
    }

    /// <summary>
    /// Tells the editor that a switch changed, so that it updates <see cref="HasChanges"/>.
    /// </summary>
    public void OnSwitchEdited() => OnPropertyChanged(nameof(HasChanges));

    /// <summary>
    /// Checks all the switches together: the text fields, each configuration, and the conflicts between switches.
    /// </summary>
    /// <param name="models">The configurations, one for each switch in the list.</param>
    /// <returns>The problems. An empty list when all the switches are correct.</returns>
    private IReadOnlyList<string> Validate(out List<(SwitchItemViewModel Item, VirtualSwitch Model)> models)
    {
        var problems = new List<string>();
        models = new List<(SwitchItemViewModel, VirtualSwitch)>(Switches.Count);
        foreach (SwitchItemViewModel item in Switches)
        {
            VirtualSwitch model = item.ToModel(out IReadOnlyList<string> fieldErrors);
            problems.AddRange(fieldErrors);
            models.Add((item, model));
        }

        VirtualSwitch[] all = models.Select(m => m.Model).ToArray();
        foreach ((SwitchItemViewModel item, VirtualSwitch model) in models)
        {
            // The Default Switch cannot change, so do not report its configuration. Other switches still see it.
            if (!item.IsReadOnly && item.IsDirty)
            {
                problems.AddRange(SwitchValidator.Validate(model, all));
            }
        }

        return problems.Distinct().ToList();
    }

    /// <summary>
    /// Adds a new host-only switch with a free name and selects it.
    /// </summary>
    private void AddSwitch()
    {
        string name = "New Virtual Switch";
        for (int i = 2; Switches.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)); i++)
        {
            name = $"New Virtual Switch {i}";
        }

        var item = new SwitchItemViewModel(this, new VirtualSwitch { Name = name, Type = SwitchType.Internal });
        Switches.Add(item);
        SelectedSwitch = item;
        OnPropertyChanged(nameof(HasChanges));
    }

    /// <summary>
    /// Removes the selected switch from the list. The switch is removed from the host when the user applies the edits.
    /// </summary>
    private void RemoveSelected()
    {
        if (SelectedSwitch is not { IsReadOnly: false } item)
        {
            return;
        }

        int index = Switches.IndexOf(item);
        Switches.Remove(item);
        if (!item.IsNew)
        {
            _removed.Add(item);
        }

        SelectedSwitch = Switches.Count == 0 ? null : Switches[Math.Min(index, Switches.Count - 1)];
        OnPropertyChanged(nameof(HasChanges));
    }
}
