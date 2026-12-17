using System.Collections.ObjectModel;
using System.Net;
using HyperVmware.Services;
using HyperVmware.Usb;
using HyperVmware.Usb.Guest;

namespace HyperVmware.ViewModels.Usb;

/// <summary>
/// The view model of the "Removable Devices (USB)" window of one virtual machine.
/// </summary>
/// <remarks>
/// The window lists the USB devices of this computer. The user connects a device to the virtual machine, disconnects
/// it, or stops its share. The work is in <see cref="UsbPassthroughController"/>. This class holds the selection,
/// the busy state and the texts.
/// </remarks>
public sealed class UsbDevicesViewModel : ObservableObject
{
    private readonly UsbContext _context;
    private readonly HostConnection _connection;
    private IReadOnlyList<IPAddress> _guestAddresses = Array.Empty<IPAddress>();
    private UsbDeviceItemViewModel? _selectedDevice;
    private HostInterfaceAddress? _selectedServer;
    private GuestOs _selectedOs = GuestOs.Windows;
    private string _userName = string.Empty;
    private bool _force;
    private bool _isBusy;
    private bool _isHostReady;
    private string? _hostMessage;
    private string _statusText = "Reading the USB devices...";
    private string? _lastGuestCommand;

    /// <summary>
    /// Makes the view model.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="context">The USB services.</param>
    /// <param name="connection">The Hyper-V host connection.</param>
    public UsbDevicesViewModel(VmItemViewModel vm, UsbContext context, HostConnection connection)
    {
        Vm = vm;
        _context = context;
        _connection = connection;

        RefreshCommand = new RelayCommand(async _ => await RefreshDevicesAsync(), _ => !_isBusy && _isHostReady);
        DisconnectCommand = new RelayCommand(async _ => await DisconnectAsync(), _ => !_isBusy && _selectedDevice?.CanDisconnect == true);
        UnshareCommand = new RelayCommand(async _ => await UnshareAsync(), _ => !_isBusy && _selectedDevice?.CanUnshare == true);
    }

    /// <summary>The virtual machine.</summary>
    public VmItemViewModel Vm { get; }

    /// <summary>The window title.</summary>
    public string Title => $"Removable Devices - {Vm.Name}";

    /// <summary>The USB devices of this computer.</summary>
    public ObservableCollection<UsbDeviceItemViewModel> Devices { get; } = new();

    /// <summary>The addresses of this computer that the guest can use, best first.</summary>
    public ObservableCollection<HostInterfaceAddress> ServerAddresses { get; } = new();

    /// <summary>The guest operating system families.</summary>
    public IReadOnlyList<GuestOs> GuestOsOptions { get; } = Enum.GetValues<GuestOs>();

    /// <summary>The selected device. Null when no device is selected.</summary>
    public UsbDeviceItemViewModel? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            if (SetProperty(ref _selectedDevice, value))
            {
                OnGuestCommandInputsChanged();
            }
        }
    }

    /// <summary>The address of this computer that the guest uses.</summary>
    public HostInterfaceAddress? SelectedServer
    {
        get => _selectedServer;
        set
        {
            if (SetProperty(ref _selectedServer, value))
            {
                OnGuestCommandInputsChanged();
            }
        }
    }

    /// <summary>The guest operating system family.</summary>
    public GuestOs SelectedOs
    {
        get => _selectedOs;
        set
        {
            if (SetProperty(ref _selectedOs, value))
            {
                OnPropertyChanged(nameof(CanAutoAttach));
                OnPropertyChanged(nameof(AttachMethodText));
                OnPropertyChanged(nameof(InstallHint));
                OnGuestCommandInputsChanged();
            }
        }
    }

    /// <summary>The guest user name for an automatic attach.</summary>
    public string UserName
    {
        get => _userName;
        set => SetProperty(ref _userName, value);
    }

    /// <summary>True to replace the host driver at once (usbipd "bind --force").</summary>
    public bool Force
    {
        get => _force;
        set => SetProperty(ref _force, value);
    }

    /// <summary>True while an operation runs.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    /// <summary>True when the USB/IP server is installed and usable.</summary>
    public bool IsHostReady
    {
        get => _isHostReady;
        private set => SetProperty(ref _isHostReady, value);
    }

    /// <summary>A problem with the USB/IP server, for example the install instructions. Null when there is no problem.</summary>
    public string? HostMessage
    {
        get => _hostMessage;
        private set
        {
            if (SetProperty(ref _hostMessage, value))
            {
                OnPropertyChanged(nameof(HasHostMessage));
            }
        }
    }

    /// <summary>True when <see cref="HostMessage"/> has a value.</summary>
    public bool HasHostMessage => !string.IsNullOrEmpty(_hostMessage);

    /// <summary>The status line text.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>True when the application can run the attach command in the guest.</summary>
    public bool CanAutoAttach => _context.Controller.AttacherFor(_selectedOs, _connection.IsLocal) is not null;

    /// <summary>True when the automatic attach needs a guest account.</summary>
    public bool NeedsCredential => _context.Controller.AttacherFor(_selectedOs, _connection.IsLocal)?.NeedsCredential == true;

    /// <summary>A text that tells how the guest attaches the device.</summary>
    public string AttachMethodText => _context.Controller.AttacherFor(_selectedOs, _connection.IsLocal) is { } attacher
        ? $"The application attaches the device in the guest with {attacher.Name}."
        : _connection.IsLocal
            ? "Run the guest command below in the guest after you connect."
            : "The Hyper-V host is a remote computer. Run the guest command below in the guest after you connect.";

    /// <summary>The install instructions for the USB/IP client in the guest.</summary>
    public string InstallHint => UsbGuestClient.For(_selectedOs).InstallHint;

    /// <summary>
    /// The attach command for the selected device and address, or the last command that a connect gave.
    /// Null when no device or address is selected.
    /// </summary>
    public string? GuestCommand
    {
        get
        {
            if (_selectedDevice?.Device.BusId is { } busId && _selectedServer is not null)
            {
                return UsbGuestClient.For(_selectedOs).BuildAttachCommand(_selectedServer.Address, busId);
            }

            return _lastGuestCommand;
        }
    }

    /// <summary>Reads the devices again.</summary>
    public RelayCommand RefreshCommand { get; }

    /// <summary>Disconnects the selected device from its client.</summary>
    public RelayCommand DisconnectCommand { get; }

    /// <summary>Stops the share of the selected device.</summary>
    public RelayCommand UnshareCommand { get; }

    /// <summary>
    /// Reads the server status, the addresses and the devices. Call it one time when the window opens.
    /// </summary>
    /// <returns>A task that completes when the data is read.</returns>
    public async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            UsbHostStatus status = await _context.Controller.Host.GetStatusAsync();
            HostMessage = status.Message;
            IsHostReady = status.IsReady;

            _guestAddresses = await _context.GuestAddresses.GetAddressesAsync(_connection, Vm.Id);
            ServerAddresses.Clear();
            foreach (HostInterfaceAddress address in HostAddressSelector.Rank(_context.ReadHostAddresses(), _guestAddresses.ToArray()))
            {
                ServerAddresses.Add(address);
            }

            SelectedServer = ServerAddresses.FirstOrDefault();
            OnPropertyChanged(nameof(NeedsCredential));
        }
        catch (UsbPassthroughException ex)
        {
            HostMessage = ex.Message;
            IsHostReady = false;
        }
        finally
        {
            IsBusy = false;
        }

        if (IsHostReady)
        {
            await RefreshDevicesAsync();
        }
        else
        {
            StatusText = "USB passthrough is not available.";
        }
    }

    /// <summary>
    /// Reads the devices and merges them into <see cref="Devices"/>. The selection stays the same.
    /// </summary>
    /// <returns>A task that completes when the list is updated.</returns>
    public async Task RefreshDevicesAsync()
    {
        if (!_isHostReady)
        {
            return;
        }

        try
        {
            IReadOnlyList<UsbDevice> devices = await _context.Controller.Host.GetDevicesAsync();
            Merge(devices);
            int mine = Devices.Count(d => d.IsThisVm);
            StatusText = mine == 0
                ? $"{Devices.Count} USB devices on this computer. None is connected to this virtual machine."
                : $"{Devices.Count} USB devices on this computer. {mine} connected to this virtual machine.";
        }
        catch (UsbPassthroughException ex)
        {
            StatusText = ex.Message;
        }

        OnGuestCommandInputsChanged();

        // The device states changed. Update the enabled state of the buttons.
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>
    /// Connects the selected device to the virtual machine.
    /// </summary>
    /// <param name="password">The guest password from the password box. Not used when no automatic attach is available.</param>
    /// <returns>The guest command when the user must run it in the guest, otherwise null.</returns>
    public async Task<string?> ConnectAsync(string password)
    {
        if (_selectedDevice?.Device.BusId is not { } busId || _selectedServer is null)
        {
            StatusText = "Select a device and a host address first.";
            return null;
        }

        GuestCredential? credential = NeedsCredential && !string.IsNullOrWhiteSpace(_userName)
            ? new GuestCredential(_userName.Trim(), password)
            : null;
        var request = new UsbConnectRequest(Vm.Id, busId, _selectedServer.Address, _selectedOs, _connection.IsLocal, _force, credential);

        string? command = null;
        await RunAsync($"Connecting \"{_selectedDevice.Description}\"...", async () =>
        {
            UsbConnectResult result = await _context.Controller.ConnectAsync(request);
            _lastGuestCommand = result.GuestCommand;
            command = result.IsAttached ? null : result.GuestCommand;
            return result.Message;
        });
        return command;
    }

    /// <summary>
    /// Disconnects the selected device from its client.
    /// </summary>
    /// <returns>A task that completes at the end of the operation.</returns>
    private Task DisconnectAsync()
    {
        UsbDeviceItemViewModel? item = _selectedDevice;
        if (item?.Device.BusId is not { } busId)
        {
            return Task.CompletedTask;
        }

        return RunAsync($"Disconnecting \"{item.Description}\"...", async () =>
        {
            await _context.Controller.DisconnectAsync(busId);
            return $"\"{item.Description}\" is disconnected. The host uses it again.";
        });
    }

    /// <summary>
    /// Stops the share of the selected device.
    /// </summary>
    /// <returns>A task that completes at the end of the operation.</returns>
    private Task UnshareAsync()
    {
        UsbDeviceItemViewModel? item = _selectedDevice;
        if (item?.Device.BusId is not { } busId)
        {
            return Task.CompletedTask;
        }

        return RunAsync($"Stopping the share of \"{item.Description}\"...", async () =>
        {
            await _context.Controller.Host.UnshareAsync(busId);
            return $"\"{item.Description}\" is not shared now.";
        });
    }

    /// <summary>
    /// Runs one operation with the busy state, shows its result or its error, then reads the devices again.
    /// </summary>
    /// <param name="progressText">The status text while the operation runs.</param>
    /// <param name="operation">The operation. It gives the result text.</param>
    /// <returns>A task that completes at the end of the operation.</returns>
    private async Task RunAsync(string progressText, Func<Task<string>> operation)
    {
        IsBusy = true;
        StatusText = progressText;
        string message;
        try
        {
            message = await operation();
        }
        catch (Exception ex) when (ex is UsbPassthroughException or ArgumentException)
        {
            message = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }

        await RefreshDevicesAsync();
        StatusText = message;
    }

    /// <summary>
    /// Merges a new device list into <see cref="Devices"/>. Existing rows are updated in place.
    /// </summary>
    /// <param name="devices">The new list, in display order.</param>
    private void Merge(IReadOnlyList<UsbDevice> devices)
    {
        var byKey = new Dictionary<string, UsbDeviceItemViewModel>(StringComparer.OrdinalIgnoreCase);
        foreach (UsbDeviceItemViewModel row in Devices)
        {
            byKey.TryAdd(row.Key, row);
        }

        var rows = new List<UsbDeviceItemViewModel>(devices.Count);
        foreach (UsbDevice device in devices)
        {
            if (byKey.Remove(UsbDeviceItemViewModel.KeyOf(device), out UsbDeviceItemViewModel? existing))
            {
                existing.Update(device, _guestAddresses);
                rows.Add(existing);
            }
            else
            {
                rows.Add(new UsbDeviceItemViewModel(device, _guestAddresses));
            }
        }

        // Remove the rows that are gone, then put the rows in the new order. Moves keep the selection.
        for (int i = Devices.Count - 1; i >= 0; i--)
        {
            if (!rows.Contains(Devices[i]))
            {
                Devices.RemoveAt(i);
            }
        }

        for (int i = 0; i < rows.Count; i++)
        {
            int at = Devices.IndexOf(rows[i]);
            if (at < 0)
            {
                Devices.Insert(i, rows[i]);
            }
            else if (at != i)
            {
                Devices.Move(at, i);
            }
        }
    }

    /// <summary>
    /// Sends the change events of the properties that depend on the device, the address and the operating system.
    /// </summary>
    private void OnGuestCommandInputsChanged()
    {
        OnPropertyChanged(nameof(GuestCommand));
        OnPropertyChanged(nameof(NeedsCredential));
    }
}
