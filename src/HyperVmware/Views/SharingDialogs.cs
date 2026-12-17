using System.Diagnostics;
using System.IO;
using System.Windows;
using HyperVmware.ViewModels;
using Microsoft.Win32;

namespace HyperVmware.Views;

/// <summary>
/// Shows the sharing dialogs with WPF windows and the Windows file dialogs.
/// </summary>
public sealed class SharingDialogs : ISharingDialogs
{
    private readonly Func<Window?> _owner;

    /// <summary>
    /// Makes the dialogs.
    /// </summary>
    /// <param name="owner">Gives the window that owns the dialogs.</param>
    public SharingDialogs(Func<Window?> owner)
    {
        _owner = owner;
    }

    /// <inheritdoc />
    public bool EditSharedFolders(SharedFoldersDialogViewModel model)
    {
        var dialog = new SharedFoldersDialog(model) { Owner = _owner() };
        return dialog.ShowDialog() == true;
    }

    /// <inheritdoc />
    public string? PickFolder(string title)
    {
        var dialog = new OpenFolderDialog { Title = title };
        return dialog.ShowDialog(_owner()) == true ? dialog.FolderName : null;
    }

    /// <inheritdoc />
    public IReadOnlyList<string>? PickFiles(string title)
    {
        var dialog = new OpenFileDialog { Title = title, Multiselect = true };
        return dialog.ShowDialog(_owner()) == true ? dialog.FileNames : null;
    }

    /// <inheritdoc />
    public void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { path }, UseShellExecute = true });
    }
}
