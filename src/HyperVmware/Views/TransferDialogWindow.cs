using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using HyperVmware.ViewModels;

namespace HyperVmware.Views;

/// <summary>
/// The base class of the Export and Import dialogs and the Clone wizard. It connects the window to an
/// <see cref="OperationDialogViewModelBase"/>, keeps the window open while the operation runs,
/// and gives the Browse helpers. For a remote host, call <see cref="HostFilePicker.ForHost"/> on the window.
/// </summary>
public abstract class TransferDialogWindow : Window
{
    /// <summary>
    /// Makes the window with the standard dialog settings.
    /// </summary>
    protected TransferDialogWindow()
    {
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
    }

    /// <summary>The view model of the dialog.</summary>
    protected OperationDialogViewModelBase? ViewModel { get; private set; }

    /// <summary>
    /// Connects the window to its view model. Call this in the constructor of the subclass,
    /// after InitializeComponent.
    /// </summary>
    /// <param name="viewModel">The view model.</param>
    protected void Attach(OperationDialogViewModelBase viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
        InputBindings.Add(new KeyBinding(viewModel.CancelCommand, Key.Escape, ModifierKeys.None));
        viewModel.CloseRequested += (_, _) => Close();
    }

    /// <summary>
    /// Stops the window from closing while the operation runs. The operation gets a stop request.
    /// </summary>
    /// <param name="e">The close data.</param>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (ViewModel is { IsBusy: true } vm)
        {
            e.Cancel = true;
            vm.Cancel();
        }

        base.OnClosing(e);
    }

    /// <summary>
    /// Shows the folder dialog.
    /// </summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="initial">The first folder to show. Can be empty.</param>
    /// <returns>The folder, or null when the user cancels.</returns>
    protected string? BrowseFolder(string title, string initial) =>
        HostFilePicker.Pick(this, new HostFileRequest(HostFileMode.Folder, title) { InitialPath = initial });

    /// <summary>
    /// Shows the open file dialog for a Hyper-V configuration file.
    /// </summary>
    /// <param name="title">The dialog title.</param>
    /// <returns>The file, or null when the user cancels.</returns>
    protected string? BrowseConfigurationFile(string title) =>
        BrowseFile(title, "Hyper-V configuration (*.vmcx;*.xml)|*.vmcx;*.xml|All files (*.*)|*.*");

    /// <summary>
    /// Shows the open file dialog.
    /// </summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="filter">The file type filter, for example "Text (*.txt)|*.txt".</param>
    /// <returns>The file, or null when the user cancels.</returns>
    protected string? BrowseFile(string title, string filter) =>
        HostFilePicker.Pick(this, new HostFileRequest(HostFileMode.OpenFile, title) { Filter = filter });

    /// <summary>
    /// Shows the save file dialog. The dialog does not ask to replace a file, because the operations never replace files.
    /// </summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="filter">The file type filter, for example "Text (*.txt)|*.txt". The first type is selected.</param>
    /// <param name="initial">The first path. A new name without an extension gets the extension of this path.</param>
    /// <returns>The file, or null when the user cancels.</returns>
    protected string? BrowseSaveFile(string title, string filter, string initial) =>
        HostFilePicker.Pick(this, new HostFileRequest(HostFileMode.SaveFile, title)
        {
            Filter = filter,
            InitialPath = initial,
            DefaultExtension = Path.GetExtension(initial),
            OverwritePrompt = false,
        });
}
