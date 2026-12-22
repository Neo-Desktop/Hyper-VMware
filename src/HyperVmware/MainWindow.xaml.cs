using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Library;
using HyperVmware.ViewModels.Network;
using HyperVmware.ViewModels.Settings;
using HyperVmware.ViewModels.Storage;
using HyperVmware.Views;
using HyperVmware.Views.Settings;

namespace HyperVmware;

/// <summary>
/// The main window: menu, toolbar, library pane, tabs and status bar.
/// The window uses <see cref="MainViewModel"/> for its data.
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private GridLength _libraryWidth = new(250);

    /// <summary>
    /// Makes the main window.
    /// </summary>
    /// <param name="viewModel">The view model for the window.</param>
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();

        _viewModel = viewModel;
        DataContext = viewModel;
        viewModel.Library.Dialogs = new WindowLibraryDialogs(this);

        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        Closing += OnWindowClosing;
        StartPerformanceSampling();
        InitializeSelection();
        StartThumbnailBar();

        // Ctrl+D opens the settings, as in VMware Workstation.
        InputBindings.Add(new KeyBinding(new RelayCommand(_ => OpenVmSettings()), Key.D, ModifierKeys.Control));
        InitializePreferences();
    }

    /// <summary>
    /// Opens the "Virtual Machine Settings" dialog for the virtual machine of the menu item (see <see cref="TargetVm"/>).
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnVmSettingsClick(object sender, RoutedEventArgs e) => OpenVmSettings(TargetVm(sender));

    /// <summary>
    /// Opens the "Virtual Machine Settings" dialog for a virtual machine. After the dialog closes with OK, the list refreshes.
    /// </summary>
    /// <param name="vm">The virtual machine. Null for the virtual machine of the open tab, or else the selected virtual machine.</param>
    private void OpenVmSettings(VmItemViewModel? vm = null)
    {
        vm ??= _viewModel.ResolveTarget(null);
        IVmSettingsService? service = VmSettingsServiceFactory.Create(_viewModel.Service);
        if (vm is null || service is null)
        {
            MessageBox.Show(this, "Connect to a host and select a virtual machine first.", "Virtual Machine Settings", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new VmSettingsDialog(new VmSettingsDialogViewModel(service, vm.Id, vm.Name)) { Owner = this }.ForHost(_viewModel.Connection);
        if (dialog.ShowDialog() == true)
        {
            _viewModel.RefreshCommand.Execute(null);
        }
    }

    /// <summary>
    /// Shows or hides the library column when <see cref="MainViewModel.IsLibraryVisible"/> changes.
    /// </summary>
    /// <param name="sender">The view model.</param>
    /// <param name="e">The name of the property that changed.</param>
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.IsLibraryVisible))
        {
            return;
        }

        if (_viewModel.IsLibraryVisible)
        {
            LibraryColumn.MinWidth = 160;
            LibraryColumn.Width = _libraryWidth;
        }
        else
        {
            _libraryWidth = LibraryColumn.Width;
            LibraryColumn.MinWidth = 0;
            LibraryColumn.Width = new GridLength(0);
        }
    }

    /// <summary>
    /// Opens the tab of the virtual machine that the user selects in the library.
    /// </summary>
    /// <param name="sender">The library tree.</param>
    /// <param name="e">The old and the new selection.</param>
    private void OnLibrarySelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is VmItemViewModel vm)
        {
            _viewModel.SelectedHost = null;
            _viewModel.SelectedVm = vm;
            _viewModel.OpenVmCommand.Execute(vm);
        }
        else if (e.NewValue is HostNodeViewModel { Host: { } host })
        {
            // A host node is selected. The host commands now use this host.
            _viewModel.SelectedVm = null;
            _viewModel.SelectedHost = host;
            _viewModel.GoHomeCommand.Execute(null);
        }
    }

    /// <summary>
    /// Gives the Name column all the width that the other columns do not use,
    /// so that all the columns fit without a horizontal scroll bar.
    /// </summary>
    /// <param name="sender">The virtual machine list.</param>
    /// <param name="e">Not used.</param>
    private void OnVmListSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is not ListView { View: GridView grid } list || grid.Columns.Count == 0)
        {
            return;
        }

        const double NameMinWidth = 160;

        // Space for the border, the padding and a possible vertical scroll bar.
        double reserved = SystemParameters.VerticalScrollBarWidth + 8;
        double others = grid.Columns.Skip(1).Sum(c => c.ActualWidth);
        grid.Columns[0].Width = Math.Max(NameMinWidth, list.ActualWidth - others - reserved);
    }

    /// <summary>
    /// Opens the tab of a virtual machine when the user double-clicks its row in the Home list.
    /// </summary>
    /// <param name="sender">The list row.</param>
    /// <param name="e">Not used.</param>
    private void OnVmRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListViewItem { DataContext: VmItemViewModel vm })
        {
            _viewModel.OpenVmCommand.Execute(vm);
        }
    }

    /// <summary>
    /// Opens the tab of a virtual machine when the user pushes Enter on its row in the Home list.
    /// F2 renames the virtual machine and Delete deletes it from the disk, after a confirmation.
    /// </summary>
    /// <param name="sender">The list row.</param>
    /// <param name="e">The key data.</param>
    private void OnVmRowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is ListViewItem { DataContext: VmItemViewModel vm })
        {
            _viewModel.OpenVmCommand.Execute(vm);
            e.Handled = true;
        }
        else if (sender is ListViewItem item && TryRunVmKey(e.Key, item))
        {
            e.Handled = true;
        }
    }

    /// <summary>
    /// Shows the "Connect to Server" dialog and connects to the host that the user types.
    /// The dialog stays open until the connection is good or the user cancels.
    /// </summary>
    /// <param name="sender">The menu item, tile or link.</param>
    /// <param name="e">Not used.</param>
    private void OnConnectClick(object sender, RoutedEventArgs e)
    {
        var dialog = new ConnectDialog(_viewModel) { Owner = this };
        dialog.ShowDialog();
    }

    /// <summary>
    /// Shows the "Connect to Server" dialog with the name and the user of a host node, so that the user can
    /// connect to the host with other credentials.
    /// </summary>
    /// <param name="sender">The menu item of the host node.</param>
    /// <param name="e">Not used.</param>
    private void OnConnectAsClick(object sender, RoutedEventArgs e)
    {
        HostViewModel? host = HostOf(sender) ?? _viewModel.CurrentHost;
        new ConnectDialog(_viewModel, host?.Connection) { Owner = this }.ShowDialog();
    }

    /// <summary>
    /// Connects again to the host of a host node, with its saved credentials.
    /// </summary>
    /// <param name="sender">The menu item of the host node.</param>
    /// <param name="e">Not used.</param>
    private void OnHostConnectClick(object sender, RoutedEventArgs e) => _viewModel.ReconnectHostCommand.Execute(HostOf(sender));

    /// <summary>
    /// Disconnects the host of a host node. The host stays in the library.
    /// </summary>
    /// <param name="sender">The menu item of the host node.</param>
    /// <param name="e">Not used.</param>
    private void OnHostDisconnectClick(object sender, RoutedEventArgs e) => _viewModel.DisconnectHostCommand.Execute(HostOf(sender));

    /// <summary>
    /// Removes the host of a host node from the library, after the user agrees.
    /// </summary>
    /// <param name="sender">The menu item of the host node, or the File menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnHostRemoveClick(object sender, RoutedEventArgs e)
    {
        HostViewModel? host = HostOf(sender) ?? _viewModel.CurrentHost;
        if (host is null)
        {
            return;
        }

        MessageBoxResult answer = MessageBox.Show(
            this,
            $"Remove \"{host.DisplayName}\" from the library?\n\nThe virtual machines on the host do not change. The saved password of the host is deleted.",
            "Remove Server",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);
        if (answer == MessageBoxResult.OK)
        {
            _viewModel.RemoveHostCommand.Execute(host);
        }
    }

    /// <summary>
    /// Gives the host of the data of a menu item: a host node or a host.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <returns>The host, or null when the menu item has no host.</returns>
    private static HostViewModel? HostOf(object sender) => (sender as FrameworkElement)?.DataContext switch
    {
        HostNodeViewModel node => node.Host,
        HostViewModel host => host,
        _ => null,
    };

    /// <summary>
    /// Opens the Virtual Network Editor for the connected host.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnNetworkEditorClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Connection is not { } connection)
        {
            return;
        }

        var editor = new NetworkEditorViewModel(App.NetworkServiceFactory(connection));
        new NetworkEditorWindow(editor) { Owner = this }.ShowDialog();
    }

    /// <summary>
    /// Opens the Virtual SAN Manager for the connected host.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnVirtualSanManagerClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Connection is { } connection)
        {
            new VirtualSanManagerWindow(new VirtualSanManagerViewModel(App.VirtualSanServiceFactory(connection))) { Owner = this }.ShowDialog();
        }
    }

    /// <summary>
    /// Shows the "Remote Console Access" dialog for a virtual machine: the one of the clicked link,
    /// or else the selected one.
    /// </summary>
    /// <param name="sender">The link or the menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnRemoteAccessClick(object sender, RoutedEventArgs e)
    {
        VmItemViewModel? vm = (sender as FrameworkElement)?.DataContext as VmItemViewModel ?? _viewModel.SelectedVm;
        if (vm?.Host is not { } host)
        {
            return;
        }

        new RemoteAccessDialog(vm, host.Connection, host.Vnc) { Owner = this }.ShowDialog();
    }

    /// <summary>
    /// Shows the "Removable Devices" window for a virtual machine: the one of the clicked link, or else the selected one.
    /// </summary>
    /// <param name="sender">The link or the menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnUsbDevicesClick(object sender, RoutedEventArgs e)
    {
        VmItemViewModel? vm = (sender as FrameworkElement)?.DataContext as VmItemViewModel ?? _viewModel.SelectedVm;
        if (vm is null || _viewModel.ConnectionFor(vm) is not { } connection || App.Usb is not { } usb)
        {
            return;
        }

        var viewModel = new ViewModels.Usb.UsbDevicesViewModel(vm, usb, connection);
        new UsbDevicesDialog(viewModel) { Owner = this }.ShowDialog();
    }

    /// <summary>
    /// Opens the "Display Layout" dialog for the virtual machine of the tab or the selected virtual machine,
    /// and keeps the layout that the user selects.
    /// </summary>
    /// <param name="sender">The menu item or the toolbar button.</param>
    /// <param name="e">Not used.</param>
    private void OnDisplayLayoutClick(object sender, RoutedEventArgs e)
    {
        VmItemViewModel? vm = (sender as FrameworkElement)?.DataContext as VmItemViewModel ?? _viewModel.SelectedVm;
        if (vm is null)
        {
            return;
        }

        var dialog = new DisplayLayoutDialog(vm.Name, _viewModel.LoadDisplaySettings(vm).GetLayout()) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            _viewModel.SetMonitorLayout(vm, dialog.Layout);
        }
    }

    /// <summary>
    /// Opens the "Console Session Settings" dialog for the virtual machine of the tab or the selected virtual machine,
    /// and keeps the settings that the user selects. An open console connects again with the new settings.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnConsoleSessionSettingsClick(object sender, RoutedEventArgs e)
    {
        if (TargetVm(sender) is not { } vm)
        {
            return;
        }

        var viewModel = new ConsoleSessionSettingsViewModel(vm.Name, _viewModel.LoadDisplaySettings(vm));
        if (new ConsoleSessionSettingsDialog(viewModel) { Owner = this }.ShowDialog() == true)
        {
            _viewModel.SetSessionSettings(vm, viewModel.ToSettings());
        }
    }

    /// <summary>
    /// Closes the application, also when the background mode is on.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnExitClick(object sender, RoutedEventArgs e) => ExitApplication();
}
