using System.IO;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using HyperVmware.ViewModels;
using Microsoft.Win32;

namespace HyperVmware.Views;

/// <summary>
/// The base class of the Export and Import dialogs and the Clone wizard. It connects the window to an
/// <see cref="OperationDialogViewModelBase"/>, keeps the window open while the operation runs,
/// and gives the Browse helpers. The view model tells if Browse is possible (<see cref="OperationDialogViewModelBase.CanBrowse"/>).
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
    protected string? BrowseFolder(string title, string initial)
    {
        var dialog = new OpenFolderDialog { Title = title };
        if (Directory.Exists(initial))
        {
            dialog.InitialDirectory = initial;
        }

        return dialog.ShowDialog(this) == true ? dialog.FolderName : null;
    }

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
    protected string? BrowseFile(string title, string filter)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = filter,
            CheckFileExists = true,
        };

        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    /// <summary>
    /// Shows the save file dialog. The dialog does not ask to replace a file, because the operations never replace files.
    /// </summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="filter">The file type filter, for example "Text (*.txt)|*.txt".</param>
    /// <param name="initial">The first path. Its folder and its extension select the first folder and the first file type.</param>
    /// <returns>The file, or null when the user cancels.</returns>
    protected string? BrowseSaveFile(string title, string filter, string initial)
    {
        string extension = Path.GetExtension(initial);
        string[] patterns = filter.Split('|').Where((_, i) => i % 2 == 1).ToArray();
        var dialog = new SaveFileDialog
        {
            Title = title,
            Filter = filter,
            FilterIndex = Math.Max(0, Array.FindIndex(patterns, p => p.EndsWith(extension, StringComparison.OrdinalIgnoreCase))) + 1,
            FileName = Path.GetFileNameWithoutExtension(initial),
            AddExtension = true,
            OverwritePrompt = false,
        };
        if (Path.GetDirectoryName(initial) is { } folder && Directory.Exists(folder))
        {
            dialog.InitialDirectory = folder;
        }

        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }
}
