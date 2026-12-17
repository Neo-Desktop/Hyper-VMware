using System.Windows;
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
    }

    /// <summary>The virtual machine GUID.</summary>
    public string VmId { get; }

    /// <summary>The virtual machine display name.</summary>
    public string VmName { get; }

    /// <summary>The element that shows the console. The same element stays for the life of the console.</summary>
    public abstract FrameworkElement View { get; }

    /// <summary>A short name of the console type, for example "Remote Desktop" or "Snapshot view".</summary>
    public abstract string KindText { get; }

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
        ConsoleState.Connected => $"Connected ({KindText})",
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
    /// Gives a new element that shows the same display, for the full-screen window.
    /// Subclasses that override <see cref="EnterFullScreen"/> do not need this.
    /// </summary>
    /// <returns>The element for the full-screen window.</returns>
    protected virtual FrameworkElement CreateFullScreenView() => throw new NotSupportedException();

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
