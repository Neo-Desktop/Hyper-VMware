using System.Windows;
using HyperVmware.Models.Snapshots;
using HyperVmware.Services.Snapshots;

namespace HyperVmware.Views.Snapshots;

/// <summary>
/// Asks what to do with the snapshots of a virtual machine that powered off. The window has no owner and does not block the application,
/// because the question can occur while the main window is hidden in the notification area.
/// </summary>
public partial class PowerOffDialog : Window
{
    private PowerOffAction _answer = PowerOffAction.None;

    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="question">The virtual machine and the snapshot that a revert goes to.</param>
    public PowerOffDialog(PowerOffQuestion question)
    {
        InitializeComponent();
        Title = $"{question.VmName} - Power Off";
        MessageText.Text = question.Missed
            ? $"\"{question.VmName}\" powered off while Hyper-VMware was closed or not connected to the host. What do you want to do?"
            : $"\"{question.VmName}\" powered off. What do you want to do?";
        RevertText.Text = question.RevertTarget is { } target
            ? $"A revert goes back to the snapshot \"{target.Name}\" ({target.Created:g}). All the changes after that snapshot are lost."
            : "There is no snapshot to revert to.";
        RevertButton.IsEnabled = question.RevertTarget is not null;
    }

    /// <summary>
    /// Shows the dialog and waits for the answer.
    /// </summary>
    /// <param name="question">The question.</param>
    /// <param name="cancellationToken">Closes the dialog when the question is not applicable.</param>
    /// <returns>The selected action. <see cref="PowerOffAction.None"/> when the user keeps the state or closes the dialog.</returns>
    public static async Task<PowerOffAction> AskAsync(PowerOffQuestion question, CancellationToken cancellationToken)
    {
        var closed = new TaskCompletionSource();
        var dialog = new PowerOffDialog(question);
        dialog.Closed += (_, _) => closed.TrySetResult();
        using CancellationTokenRegistration registration = cancellationToken.Register(dialog.Close);
        dialog.Show();
        await closed.Task;
        return dialog._answer;
    }

    /// <summary>Selects the revert.</summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">Not used.</param>
    private void OnRevertClick(object sender, RoutedEventArgs e) => Answer(PowerOffAction.Revert);

    /// <summary>Selects the new snapshot.</summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">Not used.</param>
    private void OnTakeClick(object sender, RoutedEventArgs e) => Answer(PowerOffAction.TakeSnapshot);

    /// <summary>Keeps the state.</summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">Not used.</param>
    private void OnKeepClick(object sender, RoutedEventArgs e) => Answer(PowerOffAction.None);

    /// <summary>
    /// Keeps the answer and closes the dialog.
    /// </summary>
    /// <param name="action">The answer.</param>
    private void Answer(PowerOffAction action)
    {
        _answer = action;
        Close();
    }
}
