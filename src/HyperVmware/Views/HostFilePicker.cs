using System.IO;
using System.Windows;
using HyperVmware.Services;
using HyperVmware.Services.HostFiles;
using HyperVmware.ViewModels;
using Microsoft.Win32;

namespace HyperVmware.Views;

/// <summary>
/// The files of a remote host: the browser and the host name to show.
/// </summary>
/// <param name="Browser">Lists the files of the host.</param>
/// <param name="HostName">The host name.</param>
public sealed record RemoteFiles(IHostFileBrowser Browser, string HostName);

/// <summary>
/// Asks the user for a file or a folder on the Hyper-V host. For this computer, the Windows dialogs open.
/// For a remote host, <see cref="HostFileDialog"/> opens. A window that works on a remote host keeps its
/// <see cref="RemoteFiles"/> in the attached property, so that each Browse button in the window finds it.
/// </summary>
public static class HostFilePicker
{
    /// <summary>The files of the remote host that a window works on. Null for this computer.</summary>
    public static readonly DependencyProperty RemoteFilesProperty = DependencyProperty.RegisterAttached(
        "RemoteFiles", typeof(RemoteFiles), typeof(HostFilePicker));

    /// <summary>
    /// Gets the files of the remote host that a window works on.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <returns>The files, or null for this computer.</returns>
    public static RemoteFiles? GetRemoteFiles(Window window) => (RemoteFiles?)window.GetValue(RemoteFilesProperty);

    /// <summary>
    /// Sets the files of the remote host that a window works on.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="files">The files, or null for this computer.</param>
    public static void SetRemoteFiles(Window window, RemoteFiles? files) => window.SetValue(RemoteFilesProperty, files);

    /// <summary>
    /// Tells a window which host it works on.
    /// </summary>
    /// <typeparam name="T">The window type.</typeparam>
    /// <param name="window">The window.</param>
    /// <param name="connection">The host. Null for this computer.</param>
    /// <returns>The same window.</returns>
    public static T ForHost<T>(this T window, HostConnection? connection)
        where T : Window
    {
        SetRemoteFiles(window, App.CreateRemoteFiles(connection));
        return window;
    }

    /// <summary>
    /// Asks for a path on the host that a window works on.
    /// </summary>
    /// <param name="owner">The window. It is also the owner of the dialog.</param>
    /// <param name="request">The type of path, the title and the file types.</param>
    /// <returns>The path, or null when the user cancels.</returns>
    public static string? Pick(Window owner, HostFileRequest request) => Pick(owner, GetRemoteFiles(owner), request);

    /// <summary>
    /// Asks for a path on a host.
    /// </summary>
    /// <param name="owner">The owner of the dialog.</param>
    /// <param name="files">The files of the remote host, or null for this computer.</param>
    /// <param name="request">The type of path, the title and the file types.</param>
    /// <returns>The path, or null when the user cancels.</returns>
    public static string? Pick(Window owner, RemoteFiles? files, HostFileRequest request)
    {
        if (files is not null)
        {
            var viewModel = new HostFileDialogViewModel(files.Browser, request, files.HostName);
            return new HostFileDialog(viewModel) { Owner = owner }.ShowDialog() == true ? viewModel.Result : null;
        }

        return request.Mode == HostFileMode.Folder ? PickLocalFolder(owner, request) : PickLocalFile(owner, request);
    }

    /// <summary>
    /// Shows the Windows folder dialog.
    /// </summary>
    /// <param name="owner">The owner of the dialog.</param>
    /// <param name="request">The title and the first folder.</param>
    /// <returns>The folder, or null when the user cancels.</returns>
    private static string? PickLocalFolder(Window owner, HostFileRequest request)
    {
        var dialog = new OpenFolderDialog { Title = request.Title };
        if (Directory.Exists(request.InitialPath))
        {
            dialog.InitialDirectory = request.InitialPath;
        }

        return dialog.ShowDialog(owner) == true ? dialog.FolderName : null;
    }

    /// <summary>
    /// Shows the Windows open dialog or save dialog.
    /// </summary>
    /// <param name="owner">The owner of the dialog.</param>
    /// <param name="request">The mode, the title, the file types and the first file.</param>
    /// <returns>The file, or null when the user cancels.</returns>
    private static string? PickLocalFile(Window owner, HostFileRequest request)
    {
        FileDialog dialog = request.Mode == HostFileMode.SaveFile
            ? new SaveFileDialog { DefaultExt = request.DefaultExtension, OverwritePrompt = request.OverwritePrompt }
            : new OpenFileDialog { CheckFileExists = true };
        dialog.Title = request.Title;
        dialog.Filter = request.Filter;

        // A path in a folder that does not exist would stop the dialog with an error, so only the name shows then.
        string? folder = Path.GetDirectoryName(request.InitialPath);
        dialog.FileName = string.IsNullOrEmpty(folder) || Directory.Exists(folder) ? request.InitialPath : Path.GetFileName(request.InitialPath);
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }
}
