using System.Collections.ObjectModel;
using System.Windows.Media.Imaging;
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
/// The view model that owns the host view models. A <see cref="HostViewModel"/> uses it to find
/// the open tabs, and to tell the window about changes.
/// </summary>
public interface IHostOwner
{
    /// <summary>
    /// Gives true when a virtual machine has an open tab.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <returns>True when the tab is open.</returns>
    bool IsTabOpen(VmItemViewModel vm);

    /// <summary>
    /// Gives true when the user looks at a virtual machine: its tab is open or it is selected.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <returns>True when the user looks at it.</returns>
    bool IsWatched(VmItemViewModel vm);

    /// <summary>
    /// Tells the owner that a virtual machine is gone from its host, so that the owner closes its tab.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    void OnVmRemoved(VmItemViewModel vm);

    /// <summary>
    /// Tells the owner that the list, the state or the error of a host changed.
    /// </summary>
    /// <param name="host">The host.</param>
    void OnHostChanged(HostViewModel host);

    /// <summary>
    /// Tells the owner that the user dropped files on the live console of a virtual machine.
    /// </summary>
    /// <param name="request">The virtual machine and the files.</param>
    void OnConsoleFilesDropped(FileDropRequest request);
}

/// <summary>
/// The factories and stores that each <see cref="HostViewModel"/> uses. All the hosts share one instance.
/// </summary>
/// <param name="ServiceFactory">Makes a service for a connection.</param>
/// <param name="Screenshots">The disk store for suspend screenshots.</param>
/// <param name="ConsoleFactory">Makes the live consoles.</param>
/// <param name="InputFactory">Makes the input service for the VNC servers of a host.</param>
/// <param name="VncSettings">The store of the VNC settings.</param>
/// <param name="LibraryStore">The store of the library folders and tags.</param>
/// <param name="DisplaySettings">The store of the display settings of each virtual machine (monitor layout, Unity).</param>
public sealed record HostServices(
    Func<HostConnection, IHyperVService> ServiceFactory,
    ScreenshotStore Screenshots,
    IConsoleFactory ConsoleFactory,
    Func<HostConnection, IVmInputService> InputFactory,
    VncSettingsStore VncSettings,
    ILibraryStore LibraryStore,
    VmDisplaySettingsStore DisplaySettings);

/// <summary>
/// The view model of one Hyper-V host in the library. It holds the connection, the service,
/// the virtual machines of the host, their screenshots, their live consoles, their VNC servers and the library folders and tags.
/// Each host connects, refreshes and fails independently of the other hosts.
/// </summary>
public sealed class HostViewModel : ObservableObject
{
    private static readonly TimeSpan LiveCaptureInterval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan RetryMinDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan RetryMaxDelay = TimeSpan.FromMinutes(5);
    private const int ScreenshotWidth = 640;
    private const int ScreenshotHeight = 480;

    private readonly IHostOwner _owner;
    private readonly HostServices _services;
    private readonly RetryBackoff _backoff = new(RetryMinDelay, RetryMaxDelay);
    private readonly Dictionary<string, (BitmapSource Frame, DateTime Time)> _lastFrames = new(StringComparer.OrdinalIgnoreCase);

    private HostConnection _connection;
    private IHyperVService? _service;
    private IVmInputService? _input;
    private VncManager? _vnc;
    private HostState _state = HostState.Disconnected;
    private string? _errorText;
    private bool _isBusy;
    private bool _shuttingDown;
    private DateTime? _lastRefresh;

    /// <summary>
    /// Makes the view model of a host. The host is not connected.
    /// </summary>
    /// <param name="owner">The main view model.</param>
    /// <param name="connection">The host and the credentials.</param>
    /// <param name="services">The factories and stores.</param>
    public HostViewModel(IHostOwner owner, HostConnection connection, HostServices services)
    {
        _owner = owner;
        _connection = connection;
        _services = services;
        Library = new LibraryViewModel(VirtualMachines, services.LibraryStore) { Host = this };
    }

    /// <summary>The host and the credentials.</summary>
    public HostConnection Connection => _connection;

    /// <summary>The identity of the host in the host list. See <see cref="HostConnection.Key"/>.</summary>
    public string Key => _connection.Key;

    /// <summary>True when the host is this computer.</summary>
    public bool IsLocal => _connection.IsLocal;

    /// <summary>The service of the host. Null when the host is not connected.</summary>
    public IHyperVService? Service => _service;

    /// <summary>The name to show: the name that the service gives, or else the name of the connection.</summary>
    public string DisplayName => _service?.HostDisplayName ?? _connection.DisplayName;

    /// <summary>The virtual machines of the host, sorted by name.</summary>
    public ObservableCollection<VmItemViewModel> VirtualMachines { get; } = new();

    /// <summary>The library of the host: folders, tags and search. The host node of the library tree is <see cref="LibraryViewModel.HostNode"/>.</summary>
    public LibraryViewModel Library { get; }

    /// <summary>The input service of the host. It also reads the display size of a guest. Null when the host is not connected.</summary>
    public IVmInputService? Input => _input;

    /// <summary>The VNC servers of the host. Null when the host is not connected.</summary>
    public VncManager? Vnc => _vnc;

    /// <summary>The connection state.</summary>
    public HostState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(IsConnected));
                OnPropertyChanged(nameof(StateText));
                OnPropertyChanged(nameof(StateGlyph));
                OnPropertyChanged(nameof(ToolTipText));
                Library.HostNode.RefreshText();
            }
        }
    }

    /// <summary>True when the host is connected.</summary>
    public bool IsConnected => _state == HostState.Connected;

    /// <summary>The state as text, for example "Connected".</summary>
    public string StateText => _state switch
    {
        HostState.Connecting => "Connecting",
        HostState.Connected => "Connected",
        HostState.Error => "Not available",
        _ => "Disconnected",
    };

    /// <summary>The Segoe icon glyph for the state: a computer when connected, a warning on error, a plug when disconnected.</summary>
    public string StateGlyph => _state switch
    {
        HostState.Error => "\uE7BA",
        HostState.Disconnected => "\uE8CD",
        HostState.Connecting => "\uE895",
        _ => "\uE770",
    };

    /// <summary>The last error text. Null when there is no error.</summary>
    public string? ErrorText
    {
        get => _errorText;
        private set
        {
            if (SetProperty(ref _errorText, value))
            {
                OnPropertyChanged(nameof(HasError));
                OnPropertyChanged(nameof(ToolTipText));
                Library.HostNode.RefreshText();
            }
        }
    }

    /// <summary>The cause of the last failure, without the retry time. Null before the first failure.</summary>
    public string? LastFailure { get; private set; }

    /// <summary>True when <see cref="ErrorText"/> has a value.</summary>
    public bool HasError => !string.IsNullOrEmpty(_errorText);

    /// <summary>The tool tip of the host node: the name, the user, the state and the error.</summary>
    public string ToolTipText
    {
        get
        {
            string user = _connection.UserName is null ? "current Windows account" : _connection.UserName;
            string text = $"{DisplayName}\nUser: {user}\nState: {StateText}";
            return HasError ? $"{text}\n{_errorText}" : text;
        }
    }

    /// <summary>True while the host connects or reads data.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    /// <summary>The time of the last good read. Null before the first read.</summary>
    public DateTime? LastRefresh => _lastRefresh;

    /// <summary>The number of running virtual machines.</summary>
    public int RunningCount => VirtualMachines.Count(v => v.State == VmState.Running);

    /// <summary>
    /// Connects to the host and reads its virtual machines.
    /// </summary>
    /// <param name="connection">
    /// New credentials. Null to use the current ones. When the connection with new credentials fails,
    /// a connected host keeps its old connection.
    /// </param>
    /// <returns>True when the connection is good.</returns>
    public async Task<bool> ConnectAsync(HostConnection? connection = null)
    {
        HostConnection target = connection ?? _connection;
        IHyperVService service = _services.ServiceFactory(target);
        bool wasConnected = IsConnected;

        IsBusy = true;
        if (!wasConnected)
        {
            State = HostState.Connecting;
        }

        _owner.OnHostChanged(this);

        try
        {
            await service.ConnectAsync();
            IReadOnlyList<VirtualMachine> list = await service.GetVirtualMachinesAsync();

            // A new service for the same host: the consoles and the VNC servers of the old service must close.
            CloseAllConsoles();
            _service = service;
            _connection = target;
            _backoff.Reset();
            OnPropertyChanged(nameof(Connection));
            OnPropertyChanged(nameof(Service));
            OnPropertyChanged(nameof(DisplayName));
            if (Library.HostName != DisplayName || !Library.IsLoaded)
            {
                Library.Load(DisplayName);
            }

            State = HostState.Connected;
            await ApplyAsync(list);
            StartVnc(service, target);
            return true;
        }
        catch (HyperVServiceException ex)
        {
            LastFailure = ex.Message;
            if (wasConnected)
            {
                // The old connection is good. Show the error, but keep the host connected.
                ErrorText = ex.Message;
            }
            else
            {
                Fail(ex.Message);
            }

            return false;
        }
        finally
        {
            IsBusy = false;
            _owner.OnHostChanged(this);
        }
    }

    /// <summary>
    /// Reads the virtual machines again. A host with an error connects again when its wait is complete.
    /// The method does nothing when the host is disconnected or busy.
    /// </summary>
    /// <param name="force">True to ignore the wait of a host with an error, for example when the user pushes F5.</param>
    /// <returns>A task that completes when the read is done.</returns>
    public async Task RefreshAsync(bool force = false)
    {
        if (IsBusy || _state is HostState.Disconnected or HostState.Connecting)
        {
            return;
        }

        if (_state == HostState.Error || _service is null)
        {
            if (force || _backoff.IsDue(DateTime.UtcNow))
            {
                await ConnectAsync();
            }

            return;
        }

        IsBusy = true;
        try
        {
            await ApplyAsync(await _service.GetVirtualMachinesAsync());
        }
        catch (HyperVServiceException ex)
        {
            LastFailure = ex.Message;
            Fail(ex.Message);
        }
        finally
        {
            IsBusy = false;
            _owner.OnHostChanged(this);
        }
    }

    /// <summary>
    /// Disconnects the host: closes its consoles and tabs, and removes its virtual machines from the lists.
    /// The host stays in the library. The application does not connect again until the user asks.
    /// </summary>
    public void Disconnect()
    {
        StopVnc();
        ClearVirtualMachines();
        Library.Sync();
        _service = null;
        _backoff.Reset();
        ErrorText = null;
        State = HostState.Disconnected;
        OnPropertyChanged(nameof(Service));
        OnPropertyChanged(nameof(DisplayName));
        _owner.OnHostChanged(this);
    }

    /// <summary>
    /// Opens a live console for each running virtual machine with an open tab, and closes each console
    /// that is not necessary (the virtual machine stopped, or its tab closed).
    /// </summary>
    public void UpdateConsoles()
    {
        foreach (VmItemViewModel vm in VirtualMachines)
        {
            if (!vm.IsRunning && vm.Unity is not null)
            {
                vm.Unity.Session.Stop();
            }

            // A shielded virtual machine blocks the console connection, so the tab shows the summary.
            // In Unity mode, the guest has one session, so the tab has no console.
            bool wanted = vm.IsRunning && !vm.IsShielded && _owner.IsTabOpen(vm) && vm.Unity is null;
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
    /// Stops the VNC servers and closes all the live consoles of the host. Call this when the window closes.
    /// </summary>
    public void Shutdown()
    {
        StopVnc();
        _shuttingDown = true;
        foreach (VmItemViewModel vm in VirtualMachines)
        {
            vm.Unity?.Session.Stop();
        }

        CloseAllConsoles();
    }

    /// <summary>
    /// Reads the display settings of a virtual machine of this host.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <returns>The settings.</returns>
    public VmDisplaySettings LoadDisplaySettings(VmItemViewModel vm) => _services.DisplaySettings.Load(_connection.Host, vm.Id);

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
    /// Keeps the console session settings of a virtual machine, and gives them to the open console.
    /// Only the session values change: the monitor layout and the Unity programs on the disk stay.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="settings">The settings with the new session values.</param>
    public void SetSessionSettings(VmItemViewModel vm, VmDisplaySettings settings)
    {
        VmDisplaySettings saved = WithSessionValues(LoadDisplaySettings(vm), settings);
        SaveDisplaySettings(vm, saved);
        vm.Console?.UseSessionSettings(saved);
    }

    /// <summary>
    /// Gives settings with the session values of other settings: basic or enhanced session, resources, resolution, Autofit Guest,
    /// the PS/2 mouse input and the scale mode. A new session value of <see cref="VmDisplaySettings"/> must also be copied here.
    /// </summary>
    /// <param name="target">The settings to change.</param>
    /// <param name="source">The settings with the session values.</param>
    /// <returns>The changed settings.</returns>
    public static VmDisplaySettings WithSessionValues(VmDisplaySettings target, VmDisplaySettings source) => target with
    {
        EnhancedSession = source.EnhancedSession,
        Resources = source.Resources,
        Resolution = source.Resolution,
        AutofitGuest = source.AutofitGuest,
        HostMouseInput = source.HostMouseInput,
        ScaleMode = source.ScaleMode,
    };

    /// <summary>
    /// Gives true when a virtual machine of this host can enter or leave Unity mode.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <returns>True when the command can run.</returns>
    public bool CanToggleUnity(VmItemViewModel vm)
        => vm.Unity is not null || (vm.IsRunning && IsConnected && _services.ConsoleFactory.SupportsUnity);

    /// <summary>
    /// Enters Unity mode for a virtual machine of this host, or leaves it. To enter, the method closes the console of the tab
    /// (the guest has one session), starts a RemoteApp session with the guest shell and shows the Unity bar.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    public void ToggleUnity(VmItemViewModel vm)
    {
        if (vm.Unity is { } running)
        {
            running.Session.Stop();
            return;
        }

        if (!IsConnected || _services.ConsoleFactory.CreateUnity(_connection, vm.Id, vm.Name) is not { } session)
        {
            return;
        }

        CloseConsole(vm);
        VmDisplaySettings display = LoadDisplaySettings(vm);
        session.Resources = display.GetResources();
        var unity = new UnitySessionViewModel(session, display, settings => SaveDisplaySettings(vm, settings));
        session.Ended += (_, _) => OnUnityEnded(vm, unity);
        vm.Unity = unity;
        new HyperVmware.Views.UnityBar(unity).Show();
        session.Start(SeamlessProgram.Shell);
    }

    /// <summary>
    /// Writes the display settings of a virtual machine of this host.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="settings">The settings.</param>
    private void SaveDisplaySettings(VmItemViewModel vm, VmDisplaySettings settings)
        => _services.DisplaySettings.Save(_connection.Host, vm.Id, settings);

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
                _owner.OnHostChanged(this);
            }
        }

        // The bar releases the control when it closes. Release the session after that.
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Background, new Action(unity.Session.Dispose));
        if (!_shuttingDown)
        {
            UpdateConsoles();
        }
    }

    /// <summary>
    /// Closes all the live consoles of the host.
    /// </summary>
    public void CloseAllConsoles()
    {
        foreach (VmItemViewModel vm in VirtualMachines)
        {
            CloseConsole(vm);
        }
    }

    /// <summary>
    /// Disconnects and releases the live console of a virtual machine, if it has one.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    public static void CloseConsole(VmItemViewModel vm)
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
    /// Removes all the virtual machines and closes their consoles and tabs.
    /// </summary>
    private void ClearVirtualMachines()
    {
        foreach (VmItemViewModel vm in VirtualMachines.ToList())
        {
            VirtualMachines.Remove(vm);
            CloseConsole(vm);
            _owner.OnVmRemoved(vm);
        }

        _lastFrames.Clear();
    }

    /// <summary>
    /// Records a failure: shows the error and sets the time of the next try.
    /// The virtual machines stay in the list, so that the open tabs stay.
    /// </summary>
    /// <param name="message">The error text.</param>
    private void Fail(string message)
    {
        TimeSpan wait = _backoff.RecordFailure(DateTime.UtcNow);
        ErrorText = $"{message} The next try is in {FormatWait(wait)}.";
        State = HostState.Error;
    }

    /// <summary>
    /// Gives a wait as short text, for example "10 seconds" or "5 minutes".
    /// </summary>
    /// <param name="wait">The wait.</param>
    /// <returns>The text.</returns>
    private static string FormatWait(TimeSpan wait)
        => wait.TotalSeconds < 90 ? $"{wait.TotalSeconds:0} seconds" : $"{wait.TotalMinutes:0} minutes";

    /// <summary>
    /// Merges a new list, then updates the screenshots and the consoles.
    /// </summary>
    /// <param name="list">The new list, sorted by name.</param>
    /// <returns>A task that completes when the screenshots are done.</returns>
    private async Task ApplyAsync(IReadOnlyList<VirtualMachine> list)
    {
        var changes = new List<(VmItemViewModel Item, VmState? Previous)>(list.Count);
        CollectionMerger.Merge(
            VirtualMachines,
            list,
            m => m.Id,
            v => v.Id,
            StringComparer.OrdinalIgnoreCase,
            create: m =>
            {
                var added = new VmItemViewModel(m, this);
                changes.Add((added, null));
                return added;
            },
            update: (item, m) =>
            {
                changes.Add((item, item.State));
                item.Update(m);
            },
            removed: gone =>
            {
                _lastFrames.Remove(gone.Id);
                CloseConsole(gone);
                _owner.OnVmRemoved(gone);
            });

        Library.Sync();
        _lastRefresh = DateTime.Now;
        ErrorText = null;
        OnPropertyChanged(nameof(LastRefresh));
        OnPropertyChanged(nameof(RunningCount));
        _owner.OnHostChanged(this);

        await UpdateScreenshotsAsync(changes);
        UpdateConsoles();
    }

    /// <summary>
    /// Stops the VNC servers of the old service, then starts the saved VNC servers of the host.
    /// </summary>
    /// <param name="service">The connected service.</param>
    /// <param name="connection">The connection.</param>
    private void StartVnc(IHyperVService service, HostConnection connection)
    {
        StopVnc();
        _input = _services.InputFactory(connection);
        _vnc = new VncManager(service, _input, _services.VncSettings, service.HostDisplayName);
        _vnc.StartSaved(VirtualMachines.ToDictionary(v => v.Id, v => v.Name, StringComparer.OrdinalIgnoreCase));
        OnPropertyChanged(nameof(Vnc));
    }

    /// <summary>
    /// Stops all the VNC servers of the host and releases the input service.
    /// </summary>
    private void StopVnc()
    {
        bool had = _vnc is not null;
        _vnc?.Dispose();
        _vnc = null;
        _input?.Dispose();
        _input = null;
        if (had)
        {
            OnPropertyChanged(nameof(Vnc));
        }
    }

    /// <summary>
    /// Makes and connects the live console of a virtual machine.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    private void OpenConsole(VmItemViewModel vm)
    {
        if (_service is null)
        {
            return;
        }

        VmConsoleBase console = _services.ConsoleFactory.Create(_service, _connection, vm.Id, vm.Name);
        console.FilesDropped += (_, paths) => _owner.OnConsoleFilesDropped(new FileDropRequest(vm, paths));
        VmDisplaySettings display = LoadDisplaySettings(vm);
        console.MonitorLayout = display.GetLayout();
        console.UseSessionSettings(display);
        console.MonitorLayoutChanged += (_, _) => SetMonitorLayout(vm, console.MonitorLayout);
        console.SessionSettingsChanged += (_, _) =>
            SaveDisplaySettings(vm, WithSessionValues(LoadDisplaySettings(vm), console.SessionSettings));
        vm.ShowSummary = false;
        vm.Console = console;
        console.Connect();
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

        string host = DisplayName;
        foreach ((VmItemViewModel item, VmState? previous) in changes)
        {
            if (item.IsSuspended)
            {
                if (previous == item.State && item.HasScreenshot)
                {
                    continue;
                }

                // At startup, use the file from an earlier session if there is one.
                if (previous is null && _services.Screenshots.Load(host, item.Id) is { } saved)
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
                    _services.Screenshots.Save(host, item.Id, picture);
                }
            }
            else if (item.State == VmState.Off)
            {
                item.Screenshot = null;
                _lastFrames.Remove(item.Id);
                if (previous != VmState.Off)
                {
                    _services.Screenshots.Delete(host, item.Id);
                }
            }
            else
            {
                item.Screenshot = null;
                bool stale = !_lastFrames.TryGetValue(item.Id, out var last) || DateTime.UtcNow - last.Time >= LiveCaptureInterval;
                bool goingDown = item.State is VmState.Saving or VmState.Pausing;
                if ((stale && _owner.IsWatched(item)) || goingDown)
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
}
