using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using HyperVmware.Usb;
using HyperVmware.ViewModels.Usb;

namespace HyperVmware.Views;

/// <summary>
/// The "Removable Devices" window. It connects USB devices of this computer to one virtual machine,
/// as the VM &gt; Removable Devices menu of VMware Workstation.
/// </summary>
public partial class UsbDevicesDialog : Window
{
    /// <summary>The time between two device list reads while the window is open.</summary>
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(3);

    private readonly UsbDevicesViewModel _viewModel;
    private readonly DispatcherTimer _timer;

    /// <summary>
    /// Makes the window.
    /// </summary>
    /// <param name="viewModel">The view model.</param>
    public UsbDevicesDialog(UsbDevicesViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;

        // The device list changes when the user plugs in a device, or when a guest attaches a device.
        _timer = new DispatcherTimer { Interval = RefreshInterval };
        _timer.Tick += async (_, _) =>
        {
            if (!_viewModel.IsBusy)
            {
                await _viewModel.RefreshDevicesAsync();
            }
        };

        Loaded += async (_, _) =>
        {
            await _viewModel.LoadAsync();
            _timer.Start();
        };
        Closed += (_, _) => _timer.Stop();
    }

    /// <summary>
    /// Connects the selected device. When the guest must run the command, the command goes to the clipboard.
    /// </summary>
    /// <param name="sender">The Connect button.</param>
    /// <param name="e">Not used.</param>
    private async void OnConnectClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.IsBusy)
        {
            return;
        }

        string? command = await _viewModel.ConnectAsync(PasswordBox.Password);
        if (command is not null)
        {
            TrySetClipboard(command);
        }
    }

    /// <summary>
    /// Connects the device of a double-clicked row, as a double click in the VMware device menu does.
    /// </summary>
    /// <param name="sender">The device list.</param>
    /// <param name="e">The mouse data.</param>
    private void OnDeviceDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.SelectedDevice?.CanConnect == true)
        {
            OnConnectClick(sender, e);
        }
    }

    /// <summary>
    /// Copies the guest command to the clipboard.
    /// </summary>
    /// <param name="sender">The Copy button.</param>
    /// <param name="e">Not used.</param>
    private void OnCopyCommandClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.GuestCommand is { } command)
        {
            TrySetClipboard(command);
        }
    }

    /// <summary>
    /// Copies the usbipd-win install command to the clipboard.
    /// </summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">Not used.</param>
    private void OnCopyInstallClick(object sender, RoutedEventArgs e) => TrySetClipboard(UsbipdHostService.InstallCommand);

    /// <summary>
    /// Puts text on the clipboard. Ignores the error when another program holds the clipboard.
    /// </summary>
    /// <param name="text">The text.</param>
    private static void TrySetClipboard(string text)
    {
        try
        {
            Clipboard.SetText(text);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // Another program has the clipboard open. The user can copy the text from the window.
        }
    }
}
