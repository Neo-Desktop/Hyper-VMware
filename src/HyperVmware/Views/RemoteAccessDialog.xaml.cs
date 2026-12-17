using System.IO;
using System.Windows;
using HyperVmware.Consoles;
using HyperVmware.Services;
using HyperVmware.ViewModels;
using Microsoft.Win32;

namespace HyperVmware.Views;

/// <summary>
/// The "Remote Console Access" dialog. It shows how another computer connects to the console of a
/// virtual machine, and saves a Remote Desktop (.rdp) file for that connection.
/// </summary>
public partial class RemoteAccessDialog : Window
{
    private readonly VmItemViewModel _vm;

    /// <summary>
    /// Makes the dialog for one virtual machine.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="connection">The host connection. The dialog uses it to find the host name.</param>
    public RemoteAccessDialog(VmItemViewModel vm, HostConnection connection)
    {
        InitializeComponent();
        _vm = vm;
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

        string text = RemoteConsoleFile.Build(HostBox.Text.Trim(), _vm.Id, EnhancedBox.IsChecked == true);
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
    /// Copies the virtual machine GUID to the clipboard.
    /// </summary>
    /// <param name="sender">The Copy button.</param>
    /// <param name="e">Not used.</param>
    private void OnCopyClick(object sender, RoutedEventArgs e) => Clipboard.SetText(_vm.Id);
}
