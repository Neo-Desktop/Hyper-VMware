using System.Windows;
using HyperVmware.ViewModels.Snapshots;

namespace HyperVmware.Views.Snapshots;

/// <summary>
/// Shows the snapshot questions as WPF dialogs. Each dialog belongs to the active window of the application:
/// the Snapshot Manager when it is open, or else the main window.
/// </summary>
public sealed class DialogSnapshotPrompts : ISnapshotPrompts
{
    /// <inheritdoc />
    public SnapshotDetails? AskNewSnapshot(string title, string message, string defaultName)
    {
        var dialog = new TakeSnapshotDialog(title, message, defaultName) { Owner = ActiveWindow() };
        return dialog.ShowDialog() == true ? dialog.Result : null;
    }

    /// <inheritdoc />
    public bool Confirm(string title, string message) =>
        MessageBox.Show(ActiveWindow(), message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    /// <summary>
    /// Gets the active window of the application.
    /// </summary>
    /// <returns>The active window, or the main window when no window is active.</returns>
    private static Window ActiveWindow() =>
        Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current.MainWindow;
}
