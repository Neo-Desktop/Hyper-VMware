using System.IO;
using System.Windows;
using HyperVmware.Consoles;
using HyperVmware.Services;
using HyperVmware.ViewModels;
using HyperVmware.Vnc;
using Microsoft.Win32;

namespace HyperVmware.Views;

/// <summary>
/// The "Remote Console Access" dialog. It shows how another computer connects to the console of a
/// virtual machine, and saves a Remote Desktop (.rdp) file for that connection.
/// </summary>
public partial class RemoteAccessDialog : Window
{
    private readonly VmItemViewModel _vm;
    private readonly VncManager? _vnc;

    /// <summary>
    /// Makes the dialog for one virtual machine.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="connection">The host connection. The dialog uses it to find the host name.</param>
    /// <param name="vnc">The VNC servers of the host. Null hides the VNC settings.</param>
    public RemoteAccessDialog(VmItemViewModel vm, HostConnection connection, VncManager? vnc)
    {
        InitializeComponent();
        _vm = vm;
        _vnc = vnc;
        LoadVncSettings();
        Intro.Text = $"Other computers can connect to the console of \"{vm.Name}\" with Remote Desktop, as with VMware remote console access.";
        HostBox.Text = RemoteConsoleFile.HostNameFor(connection);
        PortBox.Text = RdpVmConsole.ConsolePort.ToString();
        IdBox.Text = vm.Id;
    }

    /// <summary>
    /// Asks for a file name and writes the .rdp file.
    /// </summary>
    /// <param name="sender">The Save button.</param>
    /// <param name="e">Not used.</param>
    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Save Remote Desktop File",
            Filter = "Remote Desktop files (*.rdp)|*.rdp",
            FileName = $"{_vm.Name} console.rdp",
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        string text = RemoteConsoleFile.Build(
            HostBox.Text.Trim(), _vm.Id, EnhancedBox.IsChecked == true, _vm.Host?.LoadDisplaySettings(_vm).GetResources());
        try
        {
            File.WriteAllText(dialog.FileName, text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Cannot save the file: {ex.Message}", Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Shows the saved VNC settings and the server status, and follows status changes until the dialog closes.
    /// </summary>
    private void LoadVncSettings()
    {
        if (_vnc is null)
        {
            VncPanel.IsEnabled = false;
            VncStatus.Text = "Connect to a host to use VNC.";
            return;
        }

        VncSettings settings = _vnc.GetSettings(_vm.Id);
        VncEnabledBox.IsChecked = settings.Enabled;
        VncPortBox.Text = (settings.Enabled ? settings.Port : _vnc.SuggestPort(_vm.Id)).ToString();
        VncPasswordBox.Password = settings.Password;
        VncLocalBox.IsChecked = settings.LocalOnly;
        VncStatus.Text = _vnc.StatusText(_vm.Id);

        EventHandler onStatus = (_, _) => Dispatcher.BeginInvoke(() => VncStatus.Text = _vnc.StatusText(_vm.Id));
        _vnc.StatusChanged += onStatus;
        Closed += (_, _) => _vnc.StatusChanged -= onStatus;
    }

    /// <summary>
    /// Checks the VNC fields, saves them and starts or stops the server.
    /// A password is necessary when the server listens on the network.
    /// </summary>
    /// <param name="sender">The Apply button.</param>
    /// <param name="e">Not used.</param>
    private void OnVncApplyClick(object sender, RoutedEventArgs e)
    {
        if (_vnc is null)
        {
            return;
        }

        bool enabled = VncEnabledBox.IsChecked == true;
        bool localOnly = VncLocalBox.IsChecked == true;
        string password = VncPasswordBox.Password;

        if (!int.TryParse(VncPortBox.Text.Trim(), out int port) || port is < 1 or > 65535)
        {
            VncStatus.Text = "Type a port from 1 to 65535.";
            return;
        }

        if (enabled && !localOnly && password.Length == 0)
        {
            VncStatus.Text = "Type a password. A password is necessary when VNC listens on the network.";
            return;
        }

        if (password.Length > VncAuth.MaxPasswordLength)
        {
            password = password[..VncAuth.MaxPasswordLength];
            VncPasswordBox.Password = password;
        }

        string? error = _vnc.Apply(_vm.Id, _vm.Name, new VncSettings(enabled, port, password, localOnly));
        VncStatus.Text = error ?? _vnc.StatusText(_vm.Id);
    }

    /// <summary>
    /// Copies the virtual machine GUID to the clipboard.
    /// </summary>
    /// <param name="sender">The Copy button.</param>
    /// <param name="e">Not used.</param>
    private void OnCopyClick(object sender, RoutedEventArgs e) => Clipboard.SetText(_vm.Id);
}
