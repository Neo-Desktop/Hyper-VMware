using System.Windows;
using System.Windows.Controls;
using HyperVmware.ViewModels.NewVm;
using Microsoft.Win32;

namespace HyperVmware.Views.NewVm;

/// <summary>
/// The New Virtual Machine wizard window. The pages and the navigation are in <see cref="NewVmWizardViewModel"/>.
/// The window holds only the file dialogs and the password boxes, because WPF cannot bind them.
/// </summary>
public partial class NewVmWizard : Window
{
    private readonly NewVmWizardViewModel _viewModel;

    /// <summary>
    /// Makes the wizard window.
    /// </summary>
    /// <param name="viewModel">The wizard view model.</param>
    public NewVmWizard(NewVmWizardViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        viewModel.CloseRequested += OnCloseRequested;
        Loaded += async (_, _) => await viewModel.LoadAsync();
    }

    /// <summary>
    /// Closes the window with the result of the wizard.
    /// </summary>
    /// <param name="sender">The view model.</param>
    /// <param name="created">True when a virtual machine was created.</param>
    private void OnCloseRequested(object? sender, bool created)
    {
        DialogResult = created;
    }

    /// <summary>
    /// Shows a file dialog to select the installer disc image.
    /// </summary>
    /// <param name="sender">The Browse button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowseIsoClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: InstallSourcePageViewModel page })
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "Browse for ISO Image",
            Filter = "Disc images (*.iso)|*.iso|All files (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) == true)
        {
            page.IsoPath = dialog.FileName;
        }
    }

    /// <summary>
    /// Shows a file dialog to select the existing virtual hard disk.
    /// </summary>
    /// <param name="sender">The Browse button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowseDiskClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DiskPageViewModel page })
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "Browse for Virtual Hard Disk",
            Filter = "Virtual hard disks (*.vhdx;*.vhd)|*.vhdx;*.vhd|All files (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) == true)
        {
            page.ExistingPath = dialog.FileName;
        }
    }

    /// <summary>
    /// Shows a folder dialog to select the location of the virtual machine.
    /// </summary>
    /// <param name="sender">The Browse button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowseLocationClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: NamePageViewModel page })
        {
            return;
        }

        var dialog = new OpenFolderDialog { Title = "Select the Virtual Machine Location", InitialDirectory = page.Location };
        if (dialog.ShowDialog(this) == true)
        {
            page.Location = dialog.FolderName;
        }
    }

    /// <summary>
    /// Copies the text of a password box to the page. The Tag of the box tells which password it is.
    /// </summary>
    /// <param name="sender">The password box.</param>
    /// <param name="e">Not used.</param>
    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox { DataContext: EasyInstallPageViewModel page } box)
        {
            if (box.Tag as string == "Confirm")
            {
                page.ConfirmPassword = box.Password;
            }
            else
            {
                page.Password = box.Password;
            }
        }
    }

    /// <summary>
    /// Puts the saved password back into a password box when the page shows again.
    /// </summary>
    /// <param name="sender">The password box.</param>
    /// <param name="e">Not used.</param>
    private void OnPasswordLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox { DataContext: EasyInstallPageViewModel page } box)
        {
            box.Password = box.Tag as string == "Confirm" ? page.ConfirmPassword : page.Password;
        }
    }
}
