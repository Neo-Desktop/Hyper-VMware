using System.Windows;
using System.Windows.Input;
using HyperVmware.Services;
using HyperVmware.ViewModels;

namespace HyperVmware.Views;

/// <summary>
/// The "Connect to Server" dialog. It gets a host name and optional credentials,
/// then connects through the main view model. A new host is added to the library.
/// A host that is in the library connects again with the new credentials. The dialog closes when the connection is good.
/// </summary>
public partial class ConnectDialog : Window
{
    private readonly MainViewModel _viewModel;

    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="viewModel">The main view model that does the connection.</param>
    /// <param name="host">A host to show in the fields, for example to connect again with other credentials. Null for an empty dialog.</param>
    public ConnectDialog(MainViewModel viewModel, HostConnection? host = null)
    {
        InitializeComponent();
        _viewModel = viewModel;
        if (host is not null)
        {
            HostBox.Text = host.Host;
            UserBox.Text = host.UserName ?? string.Empty;
            FocusManager.SetFocusedElement(this, host.UserName is null ? UserBox : PasswordBox);
        }
    }

    /// <summary>
    /// Connects to the host in the dialog. On success the dialog closes.
    /// On failure the dialog shows the error and stays open.
    /// </summary>
    /// <param name="sender">The Connect button.</param>
    /// <param name="e">Not used.</param>
    private async void OnConnectClick(object sender, RoutedEventArgs e)
    {
        string host = HostBox.Text.Trim();
        if (host.Length == 0)
        {
            ShowError("Type a server name.");
            return;
        }

        string? user = string.IsNullOrWhiteSpace(UserBox.Text) ? null : UserBox.Text.Trim();
        string? password = user is null ? null : PasswordBox.Password;

        ConnectButton.IsEnabled = false;
        ErrorLabel.Visibility = Visibility.Collapsed;
        Cursor = System.Windows.Input.Cursors.Wait;

        try
        {
            bool remember = RememberBox.IsChecked == true;
            bool ok = await _viewModel.ConnectAsync(new HostConnection(host, user, password), remember);
            if (ok)
            {
                DialogResult = true;
                return;
            }

            ShowError(_viewModel.LastConnectError ?? "The connection failed.");
        }
        finally
        {
            ConnectButton.IsEnabled = true;
            ClearValue(CursorProperty);
        }
    }

    /// <summary>
    /// Shows an error text under the input fields.
    /// </summary>
    /// <param name="message">The text to show.</param>
    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.Visibility = Visibility.Visible;
    }
}
