using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Network;
using HyperVmware.ViewModels.Settings;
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
    private readonly ListCollectionView _libraryView;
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

        // The library has its own view of the list, so that its search filter does not change the Home tab list.
        _libraryView = new ListCollectionView(viewModel.VirtualMachines);
        HostNode.ItemsSource = _libraryView;

        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        Closing += (_, _) => viewModel.Shutdown();

        // Ctrl+D opens the settings, as in VMware Workstation.
        InputBindings.Add(new KeyBinding(new RelayCommand(_ => OpenVmSettings()), Key.D, ModifierKeys.Control));
    }

    /// <summary>
    /// Opens the "Virtual Machine Settings" dialog for the selected virtual machine.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnVmSettingsClick(object sender, RoutedEventArgs e) => OpenVmSettings();

    /// <summary>
    /// Opens the "Virtual Machine Settings" dialog for the virtual machine of the open tab, or else for the selected virtual machine.
    /// After the dialog closes with OK, the list refreshes.
    /// </summary>
    private void OpenVmSettings()
    {
        VmItemViewModel? vm = _viewModel.SelectedTab as VmItemViewModel ?? _viewModel.SelectedVm;
        IVmSettingsService? service = VmSettingsServiceFactory.Create(_viewModel.Service);
        if (vm is null || service is null)
        {
            MessageBox.Show(this, "Connect to a host and select a virtual machine first.", "Virtual Machine Settings", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new VmSettingsDialog(new VmSettingsDialogViewModel(service, vm.Id, vm.Name)) { Owner = this };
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
            _viewModel.SelectedVm = vm;
            _viewModel.OpenVmCommand.Execute(vm);
        }
        else if (e.NewValue is not null)
        {
            // The host node is selected.
            _viewModel.GoHomeCommand.Execute(null);
        }
    }

    /// <summary>
    /// Filters the library tree by the search text. The filter ignores case.
    /// </summary>
    /// <param name="sender">The search box.</param>
    /// <param name="e">Not used.</param>
    private void OnLibrarySearchChanged(object sender, TextChangedEventArgs e)
    {
        string text = LibrarySearch.Text.Trim();
        _libraryView.Filter = text.Length == 0
            ? null
            : item => item is VmItemViewModel vm && vm.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase);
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
    /// Shows the "Remote Console Access" dialog for a virtual machine: the one of the clicked link,
    /// or else the selected one.
    /// </summary>
    /// <param name="sender">The link or the menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnRemoteAccessClick(object sender, RoutedEventArgs e)
    {
        VmItemViewModel? vm = (sender as FrameworkElement)?.DataContext as VmItemViewModel ?? _viewModel.SelectedVm;
        if (vm is null || _viewModel.Connection is null)
        {
            return;
        }

        new RemoteAccessDialog(vm, _viewModel.Connection) { Owner = this }.ShowDialog();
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
    /// Shows the "About" box.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnAboutClick(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            this,
            "Hyper-VMware\n\nA VMware-style console for Microsoft Hyper-V.",
            "About Hyper-VMware",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    /// <summary>
    /// Closes the application.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnExitClick(object sender, RoutedEventArgs e) => Close();
}
