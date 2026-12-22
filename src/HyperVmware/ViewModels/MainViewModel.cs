using System.Collections.ObjectModel;
using System.Windows.Threading;
using HyperVmware.Consoles;
using HyperVmware.Displays;
using HyperVmware.Library;
using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.Services.Hosts;
using HyperVmware.ViewModels.Library;
using HyperVmware.Vnc;

namespace HyperVmware.ViewModels;

/// <summary>
/// The view model of the main window. It holds the Hyper-V hosts of the library, the list of all
/// virtual machines, the open tabs and the status bar text.
/// </summary>
public sealed class MainViewModel : ObservableObject, IHostOwner
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(5);

    private readonly HostServices _hostServices;
    private readonly HostListStore? _hostStore;
    private readonly ICredentialStore _credentials;
    private readonly DispatcherTimer _timer;
    private readonly List<VmItemViewModel> _allScratch = new();
    private object? _selectedTab;
    private VmItemViewModel? _selectedVm;
    private HostViewModel? _selectedHost;
    private string _statusText = "Not connected.";
    private string? _errorText;
    private string? _activityText;
    private bool _isRefreshing;
    private bool _isLibraryVisible = true;

    /// <summary>
    /// Makes the main view model.
    /// </summary>
    /// <param name="serviceFactory">Makes a service for a host connection.</param>
    /// <param name="screenshots">The disk store for suspend screenshots. Null to use the default folder.</param>
    /// <param name="consoleFactory">Makes the live consoles. Null to use snapshot consoles.</param>
    /// <param name="inputFactory">Makes the input service for the VNC servers. Null to use the demo input service.</param>
    /// <param name="vncSettings">The VNC settings store. Null to use the default file.</param>
    /// <param name="libraryStore">The store for the library folders and tags. Null to use the JSON files of the current user.</param>
    /// <param name="displaySettings">The disk store for the display settings of each virtual machine. Null to use the default folder.</param>
    /// <param name="hostStore">Keeps the host list between sessions. Null to keep nothing (demo mode).</param>
    /// <param name="credentials">Keeps the saved passwords. Null to keep them in memory only.</param>
    public MainViewModel(
        Func<HostConnection, IHyperVService> serviceFactory,
        ScreenshotStore? screenshots = null,
        IConsoleFactory? consoleFactory = null,
        Func<HostConnection, IVmInputService>? inputFactory = null,
        VncSettingsStore? vncSettings = null,
        ILibraryStore? libraryStore = null,
        VmDisplaySettingsStore? displaySettings = null,
        HostListStore? hostStore = null,
        ICredentialStore? credentials = null)
    {
        _hostServices = new HostServices(
            serviceFactory,
            screenshots ?? new ScreenshotStore(),
            consoleFactory ?? new ThumbnailConsoleFactory(),
            inputFactory ?? (_ => new DemoVmInputService()),
            vncSettings ?? new VncSettingsStore(),
            libraryStore ?? new JsonLibraryStore(),
            displaySettings ?? new VmDisplaySettingsStore());
        _hostStore = hostStore;
        _credentials = credentials ?? new MemoryCredentialStore();
        Library = new LibraryPaneViewModel(Hosts, () => CurrentHost);
        Selection = new VmSelection<VmItemViewModel>((vm, on) => vm.IsMultiSelected = on);
        Selection.Changed += (_, _) =>
        {
            OnPropertyChanged(nameof(SelectionText));
            OnPropertyChanged(nameof(HasMultipleSelection));
        };
        ThumbnailBar = new ThumbnailBarViewModel(OpenVmTab);

        Home = new HomeTabViewModel(this);
        Tabs.Add(Home);
        _selectedTab = Home;

        RefreshCommand = new RelayCommand(async _ => await RefreshAsync(force: true), _ => Hosts.Count > 0 && !_isRefreshing);
        OpenVmCommand = new RelayCommand(p => OpenVmTab(p as VmItemViewModel), p => p is VmItemViewModel);
        CloseTabCommand = new RelayCommand(p => CloseTab(p), p => p is VmItemViewModel);
        ToggleLibraryCommand = new RelayCommand(_ => IsLibraryVisible = !IsLibraryVisible);
        GoHomeCommand = new RelayCommand(_ => SelectedTab = Home);
        ReconnectHostCommand = new RelayCommand(
            async p => { if (HostOf(p) is { } h) { await h.ConnectAsync(); } },
            p => HostOf(p) is { IsBusy: false });
        DisconnectHostCommand = new RelayCommand(
            p => HostOf(p)?.Disconnect(),
            p => HostOf(p) is { State: not HostState.Disconnected, IsBusy: false });
        RemoveHostCommand = new RelayCommand(p => RemoveHost(HostOf(p)), p => HostOf(p) is { IsBusy: false });
        ToggleUnityCommand = new RelayCommand(
            p => { if ((p as VmItemViewModel ?? SelectedVm) is { Host: { } host } vm) { host.ToggleUnity(vm); } },
            p => (p as VmItemViewModel ?? SelectedVm) is { Host: { } host } vm && host.CanToggleUnity(vm));

        _timer = new DispatcherTimer { Interval = RefreshInterval };
        _timer.Tick += async (_, _) => await RefreshAsync(force: false);
    }

    /// <summary>The Home tab.</summary>
    public HomeTabViewModel Home { get; }

    /// <summary>
    /// The virtual machines that the user selects in the Home list or in the library tree (Ctrl+click and Shift+click).
    /// The power and snapshot commands act on all of them (see <see cref="ResolveTargets"/>).
    /// </summary>
    public VmSelection<VmItemViewModel> Selection { get; }

    /// <summary>True when more than one virtual machine is selected. The library tree then marks each selected virtual machine.</summary>
    public bool HasMultipleSelection => Selection.IsMultiple;

    /// <summary>The status bar text for a multiple selection, for example "3 virtual machines selected". Null for one or no selection.</summary>
    public string? SelectionText => Selection.IsMultiple ? $"{Selection.Count} virtual machines selected" : null;

    /// <summary>The thumbnail bar of the powered-on virtual machines.</summary>
    public ThumbnailBarViewModel ThumbnailBar { get; }

    /// <summary>The hosts of the library, in the order that the user added them.</summary>
    public ObservableCollection<HostViewModel> Hosts { get; } = new();

    /// <summary>All virtual machines on all hosts: the virtual machines of the first host, then of the second host, and so on.</summary>
    public ObservableCollection<VmItemViewModel> VirtualMachines { get; } = new();

    /// <summary>The library pane: the hosts with their folders and tags, and the search.</summary>
    public LibraryPaneViewModel Library { get; }

    /// <summary>The open tabs: the Home tab first, then one tab for each open virtual machine.</summary>
    public ObservableCollection<object> Tabs { get; } = new();

    /// <summary>The tab that is shown.</summary>
    public object? SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (SetProperty(ref _selectedTab, value))
            {
                if (value is VmItemViewModel vm)
                {
                    // A virtual machine tab is the target of the commands, so the multiple selection ends.
                    SelectedVm = vm;
                    Selection.Select(vm);
                }

                ThumbnailBar.OnTabChanged(value);
                OnCurrentHostChanged();
            }
        }
    }

    /// <summary>The virtual machine that is selected in the library or the list.</summary>
    public VmItemViewModel? SelectedVm
    {
        get => _selectedVm;
        set
        {
            if (SetProperty(ref _selectedVm, value))
            {
                OnCurrentHostChanged();
            }
        }
    }

    /// <summary>The host node that is selected in the library. Null when a virtual machine is selected.</summary>
    public HostViewModel? SelectedHost
    {
        get => _selectedHost;
        set
        {
            if (SetProperty(ref _selectedHost, value))
            {
                OnCurrentHostChanged();
            }
        }
    }

    /// <summary>
    /// The host that the host commands and the host dialogs use: the host of the open virtual machine tab,
    /// else the host of the selected virtual machine, else the selected host node, else the first connected host.
    /// </summary>
    public HostViewModel? CurrentHost =>
        (SelectedTab as VmItemViewModel)?.Host
        ?? SelectedVm?.Host
        ?? SelectedHost
        ?? Hosts.FirstOrDefault(h => h.IsConnected)
        ?? Hosts.FirstOrDefault();

    /// <summary>The display name of the current host. "Not connected" when there is no host.</summary>
    public string HostName => CurrentHost?.DisplayName ?? "Not connected";

    /// <summary>The connection of the current host. Null when there is no host.</summary>
    public HostConnection? Connection => CurrentHost?.Connection;

    /// <summary>The service of the current host. Null when the current host is not connected.</summary>
    public IHyperVService? Service => CurrentHost?.Service;

    /// <summary>The VNC servers of the current host. Null when the current host is not connected.</summary>
    public VncManager? Vnc => CurrentHost?.Vnc;

    /// <summary>The shared folders, drag and drop and file copy commands. The application sets it at startup.</summary>
    public SharingViewModel? Sharing { get; set; }

    /// <summary>
    /// The text of a background operation for the status bar, for example the progress of a team power operation.
    /// Null when no such operation runs.
    /// </summary>
    public string? ActivityText
    {
        get => _activityText;
        set => SetProperty(ref _activityText, value);
    }

    /// <summary>Occurs when the user drops files on a live console. The target of the request is the virtual machine.</summary>
    public event EventHandler<FileDropRequest>? ConsoleFilesDropped;

    /// <summary>
    /// Finds the virtual machine for a menu command: the command parameter, then the open virtual machine tab,
    /// then the selected virtual machine.
    /// </summary>
    /// <param name="parameter">The command parameter.</param>
    /// <returns>The virtual machine, or null when there is none.</returns>
    public VmItemViewModel? ResolveTarget(object? parameter) =>
        parameter as VmItemViewModel ?? SelectedTab as VmItemViewModel ?? SelectedVm;

    /// <summary>
    /// Gives the virtual machines that a power or snapshot command acts on, with the rules of <see cref="VmSelection{T}.Resolve"/>:
    /// the multiple selection when the clicked virtual machine is in it, or when no virtual machine was clicked.
    /// Else the clicked virtual machine, or else the virtual machine of <see cref="ResolveTarget"/>.
    /// </summary>
    /// <param name="clicked">The virtual machine of the clicked row, tree item or link. Null for a toolbar button, a menu or a key.</param>
    /// <returns>The virtual machines. An empty list when there is none.</returns>
    public IReadOnlyList<VmItemViewModel> ResolveTargets(VmItemViewModel? clicked) => Selection.Resolve(clicked, ResolveTarget(null));

    /// <summary>
    /// Gives the connection of the host of a virtual machine. Use this, not <see cref="Connection"/>, for a command on a virtual machine,
    /// because the virtual machine can be on a host that is not the current host.
    /// </summary>
    /// <param name="vm">The virtual machine. Null to use the current host.</param>
    /// <returns>The connection, or null when there is no host.</returns>
    public HostConnection? ConnectionFor(VmItemViewModel? vm) => vm?.Host?.Connection ?? Connection;

    /// <summary>True when at least one host is connected.</summary>
    public bool IsConnected => Hosts.Any(h => h.IsConnected);

    /// <summary>The Guest Additions command. The application sets it at startup.</summary>
    public GuestAdditionsViewModel? GuestAdditions { get; set; }

    /// <summary>The status bar text.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>The error text of the hosts with an error. Null when there is no error.</summary>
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

    /// <summary>True while a host connects or reads data.</summary>
    public bool IsBusy => _isRefreshing || Hosts.Any(h => h.IsBusy);

    /// <summary>True when the library pane is shown.</summary>
    public bool IsLibraryVisible
    {
        get => _isLibraryVisible;
        set => SetProperty(ref _isLibraryVisible, value);
    }

    /// <summary>The summary text for the Home tab, for example "5 virtual machines on 2 hosts, 2 powered on".</summary>
    public string SummaryText
    {
        get
        {
            int total = VirtualMachines.Count;
            int running = VirtualMachines.Count(v => v.State == VmState.Running);
            int hosts = Hosts.Count(h => h.IsConnected);
            string noun = total == 1 ? "virtual machine" : "virtual machines";
            string where = hosts > 1 ? $" on {hosts} hosts" : string.Empty;
            return $"{total} {noun}{where}, {running} powered on";
        }
    }

    /// <summary>Reads the virtual machines of all hosts again. Hosts with an error try to connect again now.</summary>
    public RelayCommand RefreshCommand { get; }

    /// <summary>Opens a tab for the virtual machine in the command parameter.</summary>
    public RelayCommand OpenVmCommand { get; }

    /// <summary>Closes the virtual machine tab in the command parameter.</summary>
    public RelayCommand CloseTabCommand { get; }

    /// <summary>Shows or hides the library pane.</summary>
    public RelayCommand ToggleLibraryCommand { get; }

    /// <summary>Shows the Home tab.</summary>
    public RelayCommand GoHomeCommand { get; }

    /// <summary>Connects again to the host in the command parameter (or the current host).</summary>
    public RelayCommand ReconnectHostCommand { get; }

    /// <summary>Disconnects the host in the command parameter (or the current host). The host stays in the library.</summary>
    public RelayCommand DisconnectHostCommand { get; }

    /// <summary>Removes the host in the command parameter (or the current host) from the library and from the saved list.</summary>
    public RelayCommand RemoveHostCommand { get; }

    /// <summary>
    /// Enters or leaves Unity mode for a virtual machine (the parameter, or <see cref="SelectedVm"/>), on the host of the virtual machine.
    /// In Unity mode, the guest programs show on the host desktop as separate windows.
    /// </summary>
    public RelayCommand ToggleUnityCommand { get; }

    /// <summary>True when this computer can show Unity mode sessions.</summary>
    public bool SupportsUnity => _hostServices.ConsoleFactory.SupportsUnity;

    /// <summary>
    /// Reads the display settings of a virtual machine, from the store of its host.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <returns>The settings. The default settings when the virtual machine has no host.</returns>
    public VmDisplaySettings LoadDisplaySettings(VmItemViewModel vm) => vm.Host?.LoadDisplaySettings(vm) ?? new VmDisplaySettings();

    /// <summary>
    /// Keeps the monitor layout of a virtual machine for full screen, and gives it to the open console.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="layout">The layout, or null to use each monitor of the host.</param>
    public void SetMonitorLayout(VmItemViewModel vm, MonitorLayout? layout) => vm.Host?.SetMonitorLayout(vm, layout);

    /// <summary>
    /// Keeps the console session settings of a virtual machine (basic or enhanced session, local resources, resolution
    /// and Autofit Guest), and gives them to the open console.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="settings">The display settings with the new session settings.</param>
    public void SetSessionSettings(VmItemViewModel vm, VmDisplaySettings settings) => vm.Host?.SetSessionSettings(vm, settings);

    /// <summary>
    /// Adds the saved hosts to the library and connects to all of them at the same time.
    /// When there is no saved list, the library gets this computer. Hosts that are already in the library do not change.
    /// </summary>
    /// <param name="extraHost">A host from the command line to add, or null.</param>
    /// <returns>A task that completes when all the new hosts connected or failed.</returns>
    public async Task LoadHostsAsync(string? extraHost = null)
    {
        IReadOnlyList<SavedHost> saved = _hostStore?.Load() ?? Array.Empty<SavedHost>();
        if (saved.Count == 0)
        {
            saved = new[] { new SavedHost(HostConnection.Local.Host) };
        }

        if (!string.IsNullOrWhiteSpace(extraHost))
        {
            saved = saved.Append(new SavedHost(extraHost.Trim())).ToList();
        }

        var added = new List<HostViewModel>();
        foreach (SavedHost item in saved)
        {
            if (FindHost(item.Host) is not null)
            {
                continue;
            }

            string? password = item.UserName is null ? null : _credentials.Read(item.Host, item.UserName);
            added.Add(AddHostNode(new HostConnection(item.Host, item.UserName, password)));
        }

        SaveHostList();
        _timer.Start();
        await Task.WhenAll(added.Select(h => h.ConnectAsync()));
    }

    /// <summary>
    /// Connects to a host. A new host is added to the library and to the saved list only when the connection is good.
    /// A host that is already in the library connects again with the new credentials.
    /// </summary>
    /// <param name="connection">The host to connect to.</param>
    /// <param name="rememberPassword">True to save the password in the Windows Credential Manager.</param>
    /// <returns>True when the connection is good. On failure, <see cref="LastConnectError"/> has the cause.</returns>
    public async Task<bool> ConnectAsync(HostConnection connection, bool rememberPassword = false)
    {
        HostViewModel? host = FindHost(connection.Host);
        bool isNew = host is null;
        host ??= new HostViewModel(this, connection, _hostServices);

        if (isNew)
        {
            // Show the new host while it connects, as VMware Workstation does.
            InsertHost(host);
        }

        bool ok = await host.ConnectAsync(connection);
        LastConnectError = ok ? null : host.LastFailure;
        if (!ok)
        {
            if (isNew)
            {
                RemoveHostNode(host);
            }

            return false;
        }

        UpdateSavedPassword(connection, rememberPassword);
        SaveHostList();
        _timer.Start();
        SelectHost(host);
        return true;
    }

    /// <summary>Occurs after each refresh of the hosts, when the power states are new.</summary>
    public event EventHandler? Refreshed;

    /// <summary>The cause of the last failure of <see cref="ConnectAsync"/>. Null after a success.</summary>
    public string? LastConnectError { get; private set; }

    /// <summary>
    /// Reads the virtual machines from all hosts at the same time. A slow or failed host does not stop the other hosts.
    /// The method does nothing when a refresh is in progress.
    /// </summary>
    /// <param name="force">True to try the hosts with an error now, without their wait.</param>
    /// <returns>A task that completes when all the hosts are done.</returns>
    public async Task RefreshAsync(bool force = false)
    {
        if (_isRefreshing || Hosts.Count == 0)
        {
            return;
        }

        _isRefreshing = true;
        try
        {
            await Task.WhenAll(Hosts.ToList().Select(h => h.RefreshAsync(force)));
        }
        finally
        {
            _isRefreshing = false;
            Refreshed?.Invoke(this, EventArgs.Empty);
            OnPropertyChanged(nameof(IsBusy));

            // The power and snapshot commands depend on the power states, so ask WPF to check them again.
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>
    /// Stops the automatic refresh and closes all consoles. Call this when the window closes.
    /// </summary>
    public void Shutdown()
    {
        _timer.Stop();
        foreach (HostViewModel host in Hosts)
        {
            host.Shutdown();
        }
    }

    /// <summary>
    /// Finds a host of the library by name. All the names of one host find it (see <see cref="HostConnection.Key"/>).
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <returns>The host, or null when it is not in the library.</returns>
    public HostViewModel? FindHost(string host)
    {
        string key = HostConnection.KeyOf(host);
        return Hosts.FirstOrDefault(h => h.Key == key);
    }

    /// <inheritdoc />
    bool IHostOwner.IsTabOpen(VmItemViewModel vm) => Tabs.Contains(vm);

    /// <inheritdoc />
    bool IHostOwner.IsWatched(VmItemViewModel vm) => vm == SelectedVm || Tabs.Contains(vm);

    /// <inheritdoc />
    void IHostOwner.OnVmRemoved(VmItemViewModel vm)
    {
        CloseTab(vm);
        if (SelectedVm == vm)
        {
            SelectedVm = null;
        }
    }

    /// <inheritdoc />
    void IHostOwner.OnHostChanged(HostViewModel host) => SyncAll();

    /// <inheritdoc />
    void IHostOwner.OnConsoleFilesDropped(FileDropRequest request) => ConsoleFilesDropped?.Invoke(this, request);

    /// <summary>
    /// Updates the list of all virtual machines, the error banner and the status bar from the hosts.
    /// </summary>
    private void SyncAll()
    {
        _allScratch.Clear();
        foreach (HostViewModel host in Hosts)
        {
            _allScratch.AddRange(host.VirtualMachines);
        }

        CollectionMerger.MergeByReference(VirtualMachines, _allScratch);
        if (Selection.Count > 0)
        {
            var present = new HashSet<VmItemViewModel>(_allScratch, ReferenceEqualityComparer.Instance);
            Selection.Retain(present.Contains);
        }

        ThumbnailBar.Sync(_allScratch);

        var failed = Hosts.Where(h => h.HasError).ToList();
        ErrorText = failed.Count switch
        {
            0 => null,
            1 => $"{failed[0].DisplayName}: {failed[0].ErrorText}",
            _ => $"{failed.Count} hosts have errors. {failed[0].DisplayName}: {failed[0].ErrorText}",
        };

        int connected = Hosts.Count(h => h.IsConnected);
        DateTime? last = Hosts.Max(h => h.LastRefresh);
        StatusText = Hosts.Count switch
        {
            0 => "No hosts. Use File > Connect to Server to add a host.",
            _ when Hosts.Any(h => h.State == HostState.Connecting) && connected == 0 => "Connecting...",
            1 when connected == 1 => $"Connected to {Hosts[0].DisplayName}. Updated {last:T}.",
            _ when connected == 0 => "Not connected.",
            _ => $"Connected to {connected} of {Hosts.Count} hosts. Updated {last:T}.",
        };

        Library.UpdateSearchStatus();
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(IsBusy));
        OnCurrentHostChanged();
    }

    /// <summary>
    /// Sends the change events of the properties that come from <see cref="CurrentHost"/>.
    /// </summary>
    private void OnCurrentHostChanged()
    {
        OnPropertyChanged(nameof(CurrentHost));
        OnPropertyChanged(nameof(HostName));
        OnPropertyChanged(nameof(Connection));
        OnPropertyChanged(nameof(Service));
        OnPropertyChanged(nameof(Vnc));
    }

    /// <summary>
    /// Gives the host of a command parameter: a host, the host of a virtual machine, or else the current host.
    /// </summary>
    /// <param name="parameter">The command parameter.</param>
    /// <returns>The host, or null.</returns>
    private HostViewModel? HostOf(object? parameter) => parameter switch
    {
        HostViewModel host => host,
        VmItemViewModel vm => vm.Host,
        _ => CurrentHost,
    };

    /// <summary>
    /// Makes a host node and adds it to the end of the library. The host does not connect.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    /// <returns>The host.</returns>
    private HostViewModel AddHostNode(HostConnection connection)
    {
        var host = new HostViewModel(this, connection, _hostServices);
        InsertHost(host);
        return host;
    }

    /// <summary>
    /// Adds a host node to the end of the library, with the current search filter.
    /// </summary>
    /// <param name="host">The host.</param>
    private void InsertHost(HostViewModel host)
    {
        Hosts.Add(host);
        SyncAll();
    }

    /// <summary>
    /// Removes a host node from the library: closes its consoles and tabs. The saved list does not change.
    /// </summary>
    /// <param name="host">The host.</param>
    private void RemoveHostNode(HostViewModel host)
    {
        host.Disconnect();
        Hosts.Remove(host);
        if (SelectedHost == host)
        {
            SelectedHost = null;
        }

        SyncAll();
    }

    /// <summary>
    /// Removes a host from the library and from the saved list, and deletes its saved password.
    /// </summary>
    /// <param name="host">The host. The method does nothing when it is null.</param>
    private void RemoveHost(HostViewModel? host)
    {
        if (host is null)
        {
            return;
        }

        RemoveHostNode(host);
        TryCredential(() => _credentials.Delete(host.Connection.Host));
        SaveHostList();
    }

    /// <summary>
    /// Makes a host the current host, so that the host commands use it.
    /// </summary>
    /// <param name="host">The host.</param>
    private void SelectHost(HostViewModel host)
    {
        SelectedVm = null;
        SelectedHost = host;
        SelectedTab = Home;
    }

    /// <summary>
    /// Saves or deletes the password of a connection in the credential store.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="remember">True to save the password. False to delete a saved password.</param>
    private void UpdateSavedPassword(HostConnection connection, bool remember)
    {
        if (connection.IsLocal)
        {
            return;
        }

        if (remember && connection.UserName is { } user && !string.IsNullOrEmpty(connection.Password))
        {
            TryCredential(() => _credentials.Write(connection.Host, user, connection.Password));
        }
        else
        {
            TryCredential(() => _credentials.Delete(connection.Host));
        }
    }

    /// <summary>
    /// Runs a credential store operation. A failure shows in the status bar, but does not stop the connection.
    /// </summary>
    /// <param name="action">The operation.</param>
    private void TryCredential(Action action)
    {
        try
        {
            action();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            StatusText = $"The password could not be saved in the Credential Manager: {ex.Message}";
        }
    }

    /// <summary>
    /// Writes the host names and user names of the library to the saved list. Passwords are not in the list.
    /// </summary>
    private void SaveHostList()
        => _hostStore?.Save(Hosts.Select(h => new SavedHost(h.Connection.Host, h.Connection.UserName)));

    /// <summary>
    /// Opens a tab for a virtual machine, or shows its tab when it is already open.
    /// </summary>
    /// <param name="vm">The virtual machine. The method does nothing when it is null.</param>
    private void OpenVmTab(VmItemViewModel? vm)
    {
        if (vm is null)
        {
            return;
        }

        if (!Tabs.Contains(vm))
        {
            Tabs.Add(vm);
        }

        SelectedTab = vm;
        vm.Host?.UpdateConsoles();
    }

    /// <summary>
    /// Closes the tab of a virtual machine. The Home tab cannot close.
    /// </summary>
    /// <param name="tab">The tab to close.</param>
    private void CloseTab(object? tab)
    {
        if (tab is not VmItemViewModel vm || !Tabs.Contains(tab))
        {
            return;
        }

        int index = Tabs.IndexOf(tab);
        bool wasSelected = SelectedTab == tab;
        Tabs.Remove(tab);
        HostViewModel.CloseConsole(vm);
        if (wasSelected)
        {
            SelectedTab = Tabs[Math.Min(index, Tabs.Count - 1)];
        }
    }
}
