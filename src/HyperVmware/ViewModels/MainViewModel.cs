using System.Collections.ObjectModel;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HyperVmware.Consoles;
using HyperVmware.Library;
using HyperVmware.Displays;
using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.Vnc;
using HyperVmware.ViewModels.Library;

namespace HyperVmware.ViewModels;

/// <summary>
/// The view model of the main window. It holds the connection, the virtual machine list,
/// the open tabs and the status bar text.
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LiveCaptureInterval = TimeSpan.FromSeconds(15);
    private const int ScreenshotWidth = 640;
    private const int ScreenshotHeight = 480;

    private readonly ScreenshotStore _screenshots;
    private readonly IConsoleFactory _consoleFactory;
    private readonly Func<HostConnection, IVmInputService> _inputFactory;
    private readonly VncSettingsStore _vncSettings;
    private IVmInputService? _input;
    private VncManager? _vnc;
    private readonly VmDisplaySettingsStore _displaySettings;
    private HostConnection? _connection;
    private readonly Dictionary<string, (BitmapSource Frame, DateTime Time)> _lastFrames = new(StringComparer.OrdinalIgnoreCase);

    private readonly Func<HostConnection, IHyperVService> _serviceFactory;
    private readonly DispatcherTimer _timer;
    private IHyperVService? _service;
    private object? _selectedTab;
    private VmItemViewModel? _selectedVm;
    private string _statusText = "Not connected.";
    private string? _errorText;
    private bool _isBusy;
    private bool _isLibraryVisible = true;
    private DateTime? _lastRefresh;
    private bool _shuttingDown;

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
    public MainViewModel(
        Func<HostConnection, IHyperVService> serviceFactory,
        ScreenshotStore? screenshots = null,
        IConsoleFactory? consoleFactory = null,
        Func<HostConnection, IVmInputService>? inputFactory = null,
        VncSettingsStore? vncSettings = null,
        ILibraryStore? libraryStore = null,
        VmDisplaySettingsStore? displaySettings = null)
    {
        _inputFactory = inputFactory ?? (_ => new DemoVmInputService());
        _vncSettings = vncSettings ?? new VncSettingsStore();
        _serviceFactory = serviceFactory;
        _screenshots = screenshots ?? new ScreenshotStore();
        _consoleFactory = consoleFactory ?? new ThumbnailConsoleFactory();
        Library = new LibraryViewModel(VirtualMachines, libraryStore ?? new JsonLibraryStore());
        _displaySettings = displaySettings ?? new VmDisplaySettingsStore();

        Home = new HomeTabViewModel(this);
        Tabs.Add(Home);
        _selectedTab = Home;

        RefreshCommand = new RelayCommand(async _ => await RefreshAsync(), _ => _service is not null && !IsBusy);
        OpenVmCommand = new RelayCommand(p => OpenVmTab(p as VmItemViewModel), p => p is VmItemViewModel);
        CloseTabCommand = new RelayCommand(p => CloseTab(p), p => p is VmItemViewModel);
        ToggleLibraryCommand = new RelayCommand(_ => IsLibraryVisible = !IsLibraryVisible);
        GoHomeCommand = new RelayCommand(_ => SelectedTab = Home);
        ToggleUnityCommand = new RelayCommand(p => ToggleUnity(p as VmItemViewModel ?? SelectedVm), p => CanToggleUnity(p as VmItemViewModel ?? SelectedVm));

        _timer = new DispatcherTimer { Interval = RefreshInterval };
        _timer.Tick += async (_, _) => await RefreshAsync();
    }

    /// <summary>The Home tab.</summary>
    public HomeTabViewModel Home { get; }

    /// <summary>All virtual machines on the connected host.</summary>
    public ObservableCollection<VmItemViewModel> VirtualMachines { get; } = new();

    /// <summary>The library pane: folders, tags and search.</summary>
    public LibraryViewModel Library { get; }

    /// <summary>The open tabs: the Home tab first, then one tab for each open virtual machine.</summary>
    public ObservableCollection<object> Tabs { get; } = new();

    /// <summary>The tab that is shown.</summary>
    public object? SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (SetProperty(ref _selectedTab, value) && value is VmItemViewModel vm)
            {
                SelectedVm = vm;
            }
        }
    }

    /// <summary>The virtual machine that is selected in the library or the list.</summary>
    public VmItemViewModel? SelectedVm
    {
        get => _selectedVm;
        set => SetProperty(ref _selectedVm, value);
    }

    /// <summary>The display name of the connected host. "Not connected" when there is no connection.</summary>
    public string HostName => _service?.HostDisplayName ?? "Not connected";

    /// <summary>The connection of the connected host. Null when there is no connection.</summary>
    public HostConnection? Connection => _connection;

    /// <summary>The VNC servers of the connected host. Null when there is no connection.</summary>
    public VncManager? Vnc => _vnc;
    /// <summary>The service of the connected host. Null when there is no connection.</summary>
    public IHyperVService? Service => _service;

    /// <summary>True when a host is connected.</summary>
    public bool IsConnected => _service is not null;

    /// <summary>The Guest Additions command. The application sets it at startup.</summary>
    public GuestAdditionsViewModel? GuestAdditions { get; set; }

    /// <summary>The shared folders, drag and drop and file copy commands. The application sets it at startup.</summary>
    public SharingViewModel? Sharing { get; set; }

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

    /// <summary>The status bar text.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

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

    /// <summary>True while the application connects or reads data.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    /// <summary>True when the library pane is shown.</summary>
    public bool IsLibraryVisible
    {
        get => _isLibraryVisible;
        set => SetProperty(ref _isLibraryVisible, value);
    }

    /// <summary>The summary text for the Home tab, for example "5 virtual machines, 2 powered on".</summary>
    public string SummaryText
    {
        get
        {
            int total = VirtualMachines.Count;
            int running = VirtualMachines.Count(v => v.State == VmState.Running);
            string noun = total == 1 ? "virtual machine" : "virtual machines";
            return $"{total} {noun}, {running} powered on";
        }
    }

    /// <summary>Reads the virtual machines again.</summary>
    public RelayCommand RefreshCommand { get; }

    /// <summary>Opens a tab for the virtual machine in the command parameter.</summary>
    public RelayCommand OpenVmCommand { get; }

    /// <summary>Closes the virtual machine tab in the command parameter.</summary>
    public RelayCommand CloseTabCommand { get; }

    /// <summary>Shows or hides the library pane.</summary>
    public RelayCommand ToggleLibraryCommand { get; }

    /// <summary>Shows the Home tab.</summary>
    public RelayCommand GoHomeCommand { get; }

    /// <summary>
    /// Enters or leaves Unity mode for a virtual machine (the parameter, or <see cref="SelectedVm"/>).
    /// In Unity mode, the guest programs show on the host desktop as separate windows.
    /// </summary>
    public RelayCommand ToggleUnityCommand { get; }

    /// <summary>True when this computer can show Unity mode sessions.</summary>
    public bool SupportsUnity => _consoleFactory.SupportsUnity;

    /// <summary>
    /// Connects to a host, reads its virtual machines and starts the automatic refresh.
    /// When the connection fails, the old connection stays.
    /// </summary>
    /// <param name="connection">The host to connect to.</param>
    /// <returns>True when the connection is good.</returns>
    public async Task<bool> ConnectAsync(HostConnection connection)
    {
        IHyperVService service = _serviceFactory(connection);
        IsBusy = true;
        StatusText = $"Connecting to {service.HostDisplayName}...";

        try
        {
            await service.ConnectAsync();
            IReadOnlyList<VirtualMachine> list = await service.GetVirtualMachinesAsync();

            _timer.Stop();
            CloseAllVmTabs();
            _service = service;
            _connection = connection;
            VirtualMachines.Clear();
            _lastFrames.Clear();
            OnPropertyChanged(nameof(HostName));
            OnPropertyChanged(nameof(IsConnected));
            Library.Load(HostName);

            var changes = ApplyList(list);
            ErrorText = null;
            StartVnc(service, connection);
            await UpdateScreenshotsAsync(changes);
            UpdateConsoles();
            _timer.Start();
            return true;
        }
        catch (HyperVServiceException ex)
        {
            ErrorText = ex.Message;
            StatusText = _service is null ? "Not connected." : StatusText;
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Reads the virtual machines from the connected host and updates the list.
    /// The method does nothing when there is no connection or when a read is in progress.
    /// </summary>
    /// <returns>A task that completes when the read is done.</returns>
    public async Task RefreshAsync()
    {
        if (_service is null || IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var changes = ApplyList(await _service.GetVirtualMachinesAsync());
            ErrorText = null;
            await UpdateScreenshotsAsync(changes);
            UpdateConsoles();
        }
        catch (HyperVServiceException ex)
        {
            ErrorText = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Stops the automatic refresh. Call this when the window closes.
    /// </summary>
    public void Shutdown()
    {
        _timer.Stop();
        StopVnc();
        _shuttingDown = true;
        foreach (VmItemViewModel vm in VirtualMachines)
        {
            vm.Unity?.Session.Stop();
            CloseConsole(vm);
        }
    }

    /// <summary>
    /// Stops the VNC servers of the old host, then starts the saved VNC servers of the new host.
    /// </summary>
    /// <param name="service">The connected service of the new host.</param>
    /// <param name="connection">The connection of the new host.</param>
    private void StartVnc(IHyperVService service, HostConnection connection)
    {
        StopVnc();
        _input = _inputFactory(connection);
        _vnc = new VncManager(service, _input, _vncSettings, service.HostDisplayName);
        _vnc.StartSaved(VirtualMachines.ToDictionary(v => v.Id, v => v.Name, StringComparer.OrdinalIgnoreCase));
        OnPropertyChanged(nameof(Vnc));
    }

    /// <summary>
    /// Stops all VNC servers and releases the input service.
    /// </summary>
    private void StopVnc()
    {
        _vnc?.Dispose();
        _vnc = null;
        _input?.Dispose();
        _input = null;
    }

    /// <summary>
    /// Opens a live console for each running virtual machine with an open tab, and closes each console
    /// that is not necessary (the virtual machine stopped, or its tab closed).
    /// </summary>
    private void UpdateConsoles()
    {
        foreach (VmItemViewModel vm in VirtualMachines)
        {
            if (!vm.IsRunning && vm.Unity is not null)
            {
                vm.Unity.Session.Stop();
            }

            // A shielded virtual machine blocks the console connection, so the tab shows the summary.
            bool wanted = vm.IsRunning && !vm.IsShielded && Tabs.Contains(vm) && vm.Unity is null;
            if (wanted && vm.Console is null)
            {
                OpenConsole(vm);
            }
            else if (!wanted && vm.Console is not null)
            {
                CloseConsole(vm);
            }
            else if (wanted && vm.Console is { IsDisconnected: true, ErrorText: null })
            {
                // The guest restarted or the session ended without an error. Connect again, as VMware does.
                vm.Console.Connect();
            }
        }
    }

    /// <summary>
    /// Makes and connects the live console of a virtual machine.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    private void OpenConsole(VmItemViewModel vm)
    {
        if (_service is null || _connection is null)
        {
            return;
        }

        VmConsoleBase console = _consoleFactory.Create(_service, _connection, vm.Id, vm.Name);
        console.FilesDropped += (_, paths) => ConsoleFilesDropped?.Invoke(this, new FileDropRequest(vm, paths));
        console.MonitorLayout = LoadDisplaySettings(vm).GetLayout();
        console.MonitorLayoutChanged += (_, _) => SetMonitorLayout(vm, console.MonitorLayout);
        vm.ShowSummary = false;
        vm.Console = console;
        console.Connect();
    }

    /// <summary>
    /// Reads the display settings of a virtual machine.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <returns>The settings. The default settings when there is no connection.</returns>
    public VmDisplaySettings LoadDisplaySettings(VmItemViewModel vm)
        => _connection is null ? new VmDisplaySettings() : _displaySettings.Load(_connection.Host, vm.Id);

    /// <summary>
    /// Keeps the monitor layout of a virtual machine for full screen, and gives it to the open console.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="layout">The layout, or null to use each monitor of the host.</param>
    public void SetMonitorLayout(VmItemViewModel vm, MonitorLayout? layout)
    {
        if (vm.Console is { } console)
        {
            console.MonitorLayout = layout;
        }

        SaveDisplaySettings(vm, LoadDisplaySettings(vm) with { MonitorLayout = layout?.ToSelectedMonitorsText() });
    }

    /// <summary>
    /// Writes the display settings of a virtual machine.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="settings">The settings.</param>
    private void SaveDisplaySettings(VmItemViewModel vm, VmDisplaySettings settings)
    {
        if (_connection is not null)
        {
            _displaySettings.Save(_connection.Host, vm.Id, settings);
        }
    }

    /// <summary>
    /// Gives true when a virtual machine can enter or leave Unity mode.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <returns>True when the command can run.</returns>
    private bool CanToggleUnity(VmItemViewModel? vm)
        => vm is not null && (vm.Unity is not null || (vm.IsRunning && _connection is not null && _consoleFactory.SupportsUnity));

    /// <summary>
    /// Enters Unity mode for a virtual machine, or leaves it. To enter, the method closes the console of the tab
    /// (the guest has one session), starts a RemoteApp session with the guest shell and shows the Unity bar.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    private void ToggleUnity(VmItemViewModel? vm)
    {
        if (vm is null)
        {
            return;
        }

        if (vm.Unity is { } running)
        {
            running.Session.Stop();
            return;
        }

        if (_connection is null || _consoleFactory.CreateUnity(_connection, vm.Id, vm.Name) is not { } session)
        {
            return;
        }

        CloseConsole(vm);
        var unity = new UnitySessionViewModel(session, LoadDisplaySettings(vm), settings => SaveDisplaySettings(vm, settings));
        session.Ended += (_, _) => OnUnityEnded(vm, unity);
        vm.Unity = unity;
        new HyperVmware.Views.UnityBar(unity).Show();
        session.Start(SeamlessProgram.Shell);
    }

    /// <summary>
    /// Releases a Unity session that ended, and opens the console of the tab again.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="unity">The session that ended.</param>
    private void OnUnityEnded(VmItemViewModel vm, UnitySessionViewModel unity)
    {
        if (ReferenceEquals(vm.Unity, unity))
        {
            vm.Unity = null;
            if (unity.Session.ErrorText is { } error)
            {
                ErrorText = $"Unity mode for {vm.Name} ended: {error}";
            }
        }

        // The bar releases the control when it closes. Release the session after that.
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(unity.Session.Dispose));
        if (!_shuttingDown)
        {
            UpdateConsoles();
        }
    }

    /// <summary>
    /// Disconnects and releases the live console of a virtual machine, if it has one.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    private static void CloseConsole(VmItemViewModel vm)
    {
        VmConsoleBase? console = vm.Console;
        if (console is null)
        {
            return;
        }

        vm.Console = null;
        console.Dispose();
    }

    /// <summary>
    /// Merges a new list into <see cref="VirtualMachines"/>. Existing items are updated in place,
    /// new items are added, and items that are gone are removed (and their tabs are closed).
    /// </summary>
    /// <param name="list">The new list, sorted by name.</param>
    /// <returns>Each item in the new list with its state before the merge. The state is null for a new item.</returns>
    private List<(VmItemViewModel Item, VmState? Previous)> ApplyList(IReadOnlyList<VirtualMachine> list)
    {
        var byId = VirtualMachines.ToDictionary(v => v.Id, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var changes = new List<(VmItemViewModel Item, VmState? Previous)>(list.Count);

        for (int i = 0; i < list.Count; i++)
        {
            VirtualMachine model = list[i];
            seen.Add(model.Id);

            if (byId.TryGetValue(model.Id, out VmItemViewModel? item))
            {
                changes.Add((item, item.State));
                item.Update(model);
                int oldIndex = VirtualMachines.IndexOf(item);
                if (oldIndex != i)
                {
                    VirtualMachines.Move(oldIndex, i);
                }
            }
            else
            {
                var added = new VmItemViewModel(model);
                VirtualMachines.Insert(i, added);
                changes.Add((added, null));
            }
        }

        foreach (VmItemViewModel gone in VirtualMachines.Where(v => !seen.Contains(v.Id)).ToList())
        {
            VirtualMachines.Remove(gone);
            _lastFrames.Remove(gone.Id);
            CloseConsole(gone);
            CloseTab(gone);
            if (SelectedVm == gone)
            {
                SelectedVm = null;
            }
        }

        Library.Sync();
        _lastRefresh = DateTime.Now;
        StatusText = $"Connected to {HostName}. Updated {_lastRefresh:T}.";
        OnPropertyChanged(nameof(SummaryText));
        return changes;
    }

    /// <summary>
    /// Keeps the suspend screenshots up to date, as VMware Workstation does:
    /// <list type="bullet">
    /// <item>Suspended or paused: show the saved screenshot. When the state changes to suspended or paused,
    /// get a new picture from the host (or use the last live picture) and write it to the disk.</item>
    /// <item>Running or changing state: show no screenshot. For a virtual machine that is open or selected,
    /// keep a live picture in memory each 15 seconds, for use if the host cannot give a picture after the suspend.</item>
    /// <item>Off: show no screenshot and delete the file.</item>
    /// </list>
    /// </summary>
    /// <param name="changes">Each item with its state before the last merge.</param>
    /// <returns>A task that completes when all the pictures are done.</returns>
    private async Task UpdateScreenshotsAsync(IReadOnlyList<(VmItemViewModel Item, VmState? Previous)> changes)
    {
        if (_service is null)
        {
            return;
        }

        string host = HostName;
        foreach ((VmItemViewModel item, VmState? previous) in changes)
        {
            if (item.IsSuspended)
            {
                if (previous == item.State && item.HasScreenshot)
                {
                    continue;
                }

                // At startup, use the file from an earlier session if there is one.
                if (previous is null && _screenshots.Load(host, item.Id) is { } saved)
                {
                    item.Screenshot = saved;
                    continue;
                }

                BitmapSource? picture = await CaptureAsync(item.Id);
                if (picture is null && _lastFrames.TryGetValue(item.Id, out var last))
                {
                    picture = last.Frame;
                }

                if (picture is not null)
                {
                    item.Screenshot = picture;
                    _screenshots.Save(host, item.Id, picture);
                }
            }
            else if (item.State == VmState.Off)
            {
                item.Screenshot = null;
                _lastFrames.Remove(item.Id);
                if (previous != VmState.Off)
                {
                    _screenshots.Delete(host, item.Id);
                }
            }
            else
            {
                item.Screenshot = null;
                bool watched = item == SelectedVm || Tabs.Contains(item);
                bool stale = !_lastFrames.TryGetValue(item.Id, out var last) || DateTime.UtcNow - last.Time >= LiveCaptureInterval;
                bool goingDown = item.State is VmState.Saving or VmState.Pausing;
                if ((watched && stale) || goingDown)
                {
                    if (await CaptureAsync(item.Id) is { } frame)
                    {
                        _lastFrames[item.Id] = (frame, DateTime.UtcNow);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Gets a picture of the desktop of a virtual machine from the host.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The frozen picture, or null when the host gives no picture.</returns>
    private async Task<BitmapSource?> CaptureAsync(string vmId)
    {
        if (_service is null)
        {
            return null;
        }

        try
        {
            VmThumbnail? thumbnail = await _service.GetThumbnailAsync(vmId, ScreenshotWidth, ScreenshotHeight);
            return thumbnail is null ? null : ScreenshotStore.ToBitmap(thumbnail);
        }
        catch (HyperVServiceException)
        {
            return null;
        }
    }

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
        UpdateConsoles();
    }

    /// <summary>
    /// Closes the tab of a virtual machine. The Home tab cannot close.
    /// </summary>
    /// <param name="tab">The tab to close.</param>
    private void CloseTab(object? tab)
    {
        if (tab is not VmItemViewModel || !Tabs.Contains(tab))
        {
            return;
        }

        int index = Tabs.IndexOf(tab);
        bool wasSelected = SelectedTab == tab;
        Tabs.Remove(tab);
        CloseConsole((VmItemViewModel)tab);
        if (wasSelected)
        {
            SelectedTab = Tabs[Math.Min(index, Tabs.Count - 1)];
        }
    }

    /// <summary>
    /// Closes all the virtual machine tabs and shows the Home tab.
    /// </summary>
    private void CloseAllVmTabs()
    {
        foreach (VmItemViewModel tab in Tabs.OfType<VmItemViewModel>().ToList())
        {
            Tabs.Remove(tab);
            CloseConsole(tab);
        }

        SelectedTab = Home;
        SelectedVm = null;
    }
}
