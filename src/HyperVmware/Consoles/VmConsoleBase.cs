using System.Windows;
using HyperVmware.Displays;
using HyperVmware.Services;
using HyperVmware.ViewModels;

namespace HyperVmware.Consoles;

/// <summary>
/// The connection state of a virtual machine console.
/// </summary>
public enum ConsoleState
{
    /// <summary>The console is not connected.</summary>
    Disconnected,

    /// <summary>The console connects.</summary>
    Connecting,

    /// <summary>The console is connected and shows the live display.</summary>
    Connected,
}

/// <summary>
/// The base class for a live console of one virtual machine. A subclass supplies the view and the
/// connection. This class supplies the state, the status text and the commands for the console toolbar.
/// </summary>
public abstract class VmConsoleBase : ObservableObject, IDisposable
{
    private ConsoleState _state;
    private bool _stretch = true;
    private string? _errorText;
    private MonitorLayout? _monitorLayout;
    private bool _disposed;

    /// <summary>
    /// Makes the console base for one virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="vmName">The virtual machine display name.</param>
    protected VmConsoleBase(string vmId, string vmName)
    {
        VmId = vmId;
        VmName = vmName;

        CtrlAltDelCommand = new RelayCommand(_ => SendCtrlAltDel(), _ => State == ConsoleState.Connected && SupportsCtrlAltDel);
        FullScreenCommand = new RelayCommand(_ => EnterFullScreen(), _ => State == ConsoleState.Connected);
        ReconnectCommand = new RelayCommand(_ => Connect(), _ => State == ConsoleState.Disconnected);
        ToggleStretchCommand = new RelayCommand(_ => Stretch = !Stretch);
        MultiMonitorCommand = new RelayCommand(_ => EnterLayoutFullScreen(), _ => State == ConsoleState.Connected);
        CycleMonitorsCommand = new RelayCommand(_ => CycleMonitors(), _ => State == ConsoleState.Connected);
    }

    /// <summary>
    /// Occurs when the console changes <see cref="MonitorLayout"/> itself, for example with
    /// <see cref="CycleMonitorsCommand"/>. The owner can then keep the new layout.
    /// </summary>
    public event EventHandler? MonitorLayoutChanged;

    /// <summary>The virtual machine GUID.</summary>
    public string VmId { get; }

    /// <summary>The virtual machine display name.</summary>
    public string VmName { get; }

    /// <summary>The element that shows the console. The same element stays for the life of the console.</summary>
    public abstract FrameworkElement View { get; }

    /// <summary>A short name of the console type, for example "Remote Desktop" or "Snapshot view".</summary>
    public abstract string KindText { get; }

    /// <summary>
    /// The host monitors for <see cref="MultiMonitorCommand"/>. Null to use each monitor of the host.
    /// </summary>
    public MonitorLayout? MonitorLayout
    {
        get => _monitorLayout;
        set => SetProperty(ref _monitorLayout, value);
    }

    /// <summary>True when the console can send Ctrl+Alt+Del to the guest.</summary>
    public virtual bool SupportsCtrlAltDel => true;

    /// <summary>The connection state.</summary>
    public ConsoleState State
    {
        get => _state;
        protected set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(IsDisconnected));
            }
        }
    }

    /// <summary>True when the console is not connected. The toolbar then shows the Reconnect button.</summary>
    public bool IsDisconnected => _state == ConsoleState.Disconnected;

    /// <summary>The last connection error. Null when there is no error.</summary>
    public string? ErrorText
    {
        get => _errorText;
        protected set
        {
            if (SetProperty(ref _errorText, value))
            {
                OnPropertyChanged(nameof(StatusText));
            }
        }
    }

    /// <summary>The status text for the console toolbar.</summary>
    public string StatusText => _state switch
    {
        ConsoleState.Connected => _errorText is null ? $"Connected ({KindText})" : $"Connected ({KindText}). {_errorText}",
        ConsoleState.Connecting => "Connecting...",
        _ => _errorText is null ? "Disconnected" : $"Disconnected: {_errorText}",
    };

    /// <summary>True when the display scales to fit the console area. False shows it at its real size.</summary>
    public bool Stretch
    {
        get => _stretch;
        set
        {
            if (SetProperty(ref _stretch, value))
            {
                ApplyStretch(value);
            }
        }
    }

    /// <summary>Sends Ctrl+Alt+Del to the guest.</summary>
    public RelayCommand CtrlAltDelCommand { get; }

    /// <summary>
    /// Occurs when the user drops files or folders from the host on the console. The argument is the list of paths.
    /// A subclass whose view is not a WPF element (for example an ActiveX control) raises it with <see cref="OnFilesDropped"/>.
    /// For WPF views, the drop behavior of the tab handles the drop.
    /// </summary>
    public event EventHandler<IReadOnlyList<string>>? FilesDropped;

    /// <summary>Shows the console in full screen.</summary>
    public RelayCommand FullScreenCommand { get; }

    /// <summary>Shows the console in full screen on the monitors of <see cref="MonitorLayout"/>.</summary>
    public RelayCommand MultiMonitorCommand { get; }

    /// <summary>
    /// Adds the next host monitor to <see cref="MonitorLayout"/> and shows the console in full screen on the new layout.
    /// After the layout with all monitors, the cycle goes back to one monitor. This is the
    /// "Cycle multiple monitors" command of VMware Workstation.
    /// </summary>
    public RelayCommand CycleMonitorsCommand { get; }

    /// <summary>Connects again after a disconnect.</summary>
    public RelayCommand ReconnectCommand { get; }

    /// <summary>Switches between "fit to the area" and "real size".</summary>
    public RelayCommand ToggleStretchCommand { get; }

    /// <summary>
    /// Starts the connection. The method returns at once. <see cref="State"/> tells the progress.
    /// </summary>
    public abstract void Connect();

    /// <summary>
    /// Stops the connection. The view stays, so <see cref="Connect"/> can start again.
    /// </summary>
    public abstract void Disconnect();

    /// <summary>
    /// Raises <see cref="FilesDropped"/>. Empty lists are ignored.
    /// </summary>
    /// <param name="paths">The dropped paths.</param>
    protected void OnFilesDropped(IReadOnlyList<string> paths)
    {
        if (paths.Count > 0)
        {
            FilesDropped?.Invoke(this, paths);
        }
    }

    /// <summary>
    /// Sends Ctrl+Alt+Del to the guest. The default does nothing.
    /// </summary>
    protected virtual void SendCtrlAltDel()
    {
    }

    /// <summary>
    /// Shows the console in full screen. The default opens a full-screen window
    /// with the view that <see cref="CreateFullScreenView"/> gives. Push Ctrl+Alt+Enter or Esc to go back.
    /// </summary>
    protected virtual void EnterFullScreen()
    {
        var window = new HyperVmware.Views.FullScreenWindow(CreateFullScreenView(), VmName);
        window.Show();
    }

    /// <summary>
    /// Shows the console in full screen on more than one host monitor. The default opens one full-screen window
    /// over the bounding box of the monitors, with the view that <see cref="CreateFullScreenView"/> gives.
    /// </summary>
    /// <param name="layout">The layout. It has more than one monitor.</param>
    /// <param name="monitors">The monitors of the layout, in layout order.</param>
    protected virtual void EnterMultiMonitorFullScreen(MonitorLayout layout, IReadOnlyList<HostMonitor> monitors)
    {
        var window = new HyperVmware.Views.FullScreenWindow(CreateFullScreenView(), VmName);
        window.ShowOver(Displays.MonitorLayout.BoundsOf(monitors));
    }

    /// <summary>
    /// Gives a new element that shows the same display, for the full-screen window.
    /// Subclasses that override <see cref="EnterFullScreen"/> do not need this.
    /// </summary>
    /// <returns>The element for the full-screen window.</returns>
    protected virtual FrameworkElement CreateFullScreenView() => throw new NotSupportedException();

    /// <summary>
    /// Shows the console in full screen on the monitors of <see cref="MonitorLayout"/>. When the layout has
    /// one usable monitor, this is the same as <see cref="FullScreenCommand"/>.
    /// </summary>
    private void EnterLayoutFullScreen()
    {
        IReadOnlyList<HostMonitor> all = HostMonitors.GetAll();
        if (all.Count == 0)
        {
            EnterFullScreen();
            return;
        }

        MonitorLayout layout = (_monitorLayout ?? Displays.MonitorLayout.AllOf(all)).Normalize(all);
        if (layout.IsMultiMonitor)
        {
            EnterMultiMonitorFullScreen(layout, layout.Resolve(all));
        }
        else
        {
            EnterFullScreen();
        }
    }

    /// <summary>
    /// Changes <see cref="MonitorLayout"/> to the next step of the cycle, then shows the console in full screen.
    /// </summary>
    private void CycleMonitors()
    {
        IReadOnlyList<HostMonitor> all = HostMonitors.GetAll();
        if (all.Count == 0)
        {
            return;
        }

        MonitorLayout start = _monitorLayout ?? Displays.MonitorLayout.Single(all.FirstOrDefault(m => m.IsPrimary)?.Id ?? all[0].Id);
        MonitorLayout = start.Cycle(all);
        MonitorLayoutChanged?.Invoke(this, EventArgs.Empty);
        EnterLayoutFullScreen();
    }

    /// <summary>
    /// Changes the scale mode of the view.
    /// </summary>
    /// <param name="stretch">True to fit the area, false for the real size.</param>
    protected abstract void ApplyStretch(bool stretch);

    /// <summary>
    /// Releases the resources of the console. Subclasses release their own resources.
    /// </summary>
    /// <param name="disposing">True when called from <see cref="Dispose()"/>.</param>
    protected virtual void Dispose(bool disposing)
    {
    }

    /// <summary>
    /// Disconnects and releases the console. Call this once when the console is not necessary.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Dispose(true);
        GC.SuppressFinalize(this);
    }
}
