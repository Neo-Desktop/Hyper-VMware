using System.ComponentModel;
using System.Windows;
using HyperVmware.ViewModels;

namespace HyperVmware.Views;

/// <summary>
/// The base class of the windows that read and change settings of a host, for example the Virtual Network Editor and the
/// Virtual SAN Manager. It reads the host when the window opens, does OK and Apply, and asks before it discards changes.
/// </summary>
public abstract class HostToolWindow : Window
{
    private HostToolViewModel? _tool;

    /// <summary>The title of the message boxes of the window.</summary>
    protected abstract string ToolName { get; }

    /// <summary>
    /// Connects the window to its view model and starts to read the host when the window opens.
    /// Call this from the constructor of the subclass, after InitializeComponent.
    /// </summary>
    /// <param name="viewModel">The view model.</param>
    protected void Attach(HostToolViewModel viewModel)
    {
        _tool = viewModel;
        DataContext = viewModel;
        Loaded += async (_, _) => await viewModel.LoadAsync();
    }

    /// <summary>
    /// Asks a Yes or No question in a message box of the window.
    /// </summary>
    /// <param name="question">The question.</param>
    /// <returns>True when the user clicks Yes.</returns>
    protected bool Ask(string question) =>
        MessageBox.Show(this, question, ToolName, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

    /// <summary>
    /// Asks the user before the window closes with changes that are not applied. The window does not close while a write is in progress.
    /// </summary>
    /// <param name="e">Set Cancel to keep the window open.</param>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_tool is null)
        {
            return;
        }

        if (_tool.IsBusy)
        {
            e.Cancel = true;
            return;
        }

        if (DialogResult != true && _tool.HasChanges)
        {
            MessageBoxResult answer = MessageBox.Show(
                this, "Discard the changes that are not applied?", ToolName, MessageBoxButton.YesNo, MessageBoxImage.Question);
            e.Cancel = answer != MessageBoxResult.Yes;
        }
    }

    /// <summary>
    /// Applies the changes. The window stays open.
    /// </summary>
    /// <param name="sender">The Apply button.</param>
    /// <param name="e">Not used.</param>
    protected async void OnApplyClick(object sender, RoutedEventArgs e)
    {
        if (_tool is not null)
        {
            await _tool.ApplyAsync();
        }
    }

    /// <summary>
    /// Applies the changes and closes the window when they are applied.
    /// </summary>
    /// <param name="sender">The OK button.</param>
    /// <param name="e">Not used.</param>
    protected async void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (_tool is not null && (!_tool.HasChanges || await _tool.ApplyAsync()))
        {
            DialogResult = true;
        }
    }
}
