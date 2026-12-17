using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using HyperVmware.ViewModels;

namespace HyperVmware.Views;

/// <summary>
/// The bar of a Unity mode session. It holds the Remote Desktop control of the session and gives
/// the program menu. The bar closes when the session ends.
/// </summary>
public partial class UnityBar : Window
{
    private readonly UnitySessionViewModel _viewModel;

    /// <summary>
    /// Makes the bar for a session and puts it at the top center of the work area of the primary monitor.
    /// </summary>
    /// <param name="viewModel">The view model of the session.</param>
    public UnityBar(UnitySessionViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        ControlHost.Child = viewModel.Session.Control;
        ControlHost.Loaded += (_, _) => viewModel.Session.TryConnectPending();
        viewModel.Session.Ended += OnSessionEnded;
        viewModel.Session.PropertyChanged += OnSessionPropertyChanged;
        Loaded += (_, _) =>
        {
            Rect work = SystemParameters.WorkArea;
            Left = work.Left + ((work.Width - ActualWidth) / 2);
            Top = work.Top;
        };
    }

    /// <summary>
    /// Ends the session when the user closes the bar (for example with Alt+F4), and releases the control.
    /// </summary>
    /// <param name="e">Not used.</param>
    protected override void OnClosed(EventArgs e)
    {
        _viewModel.Session.Ended -= OnSessionEnded;
        _viewModel.Session.PropertyChanged -= OnSessionPropertyChanged;
        _viewModel.Session.Stop();
        ControlHost.Child = null;
        base.OnClosed(e);
    }

    /// <summary>
    /// Ends Unity mode when the user pushes Ctrl+Shift+U, as in VMware Workstation.
    /// </summary>
    /// <param name="e">The key data.</param>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.U && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            _viewModel.ExitCommand.Execute(null);
            e.Handled = true;
            return;
        }

        base.OnPreviewKeyDown(e);
    }

    /// <summary>
    /// Closes the bar when the session ends.
    /// </summary>
    /// <param name="sender">The session.</param>
    /// <param name="e">Not used.</param>
    private void OnSessionEnded(object? sender, EventArgs e) => Dispatcher.BeginInvoke(Close);

    /// <summary>
    /// Updates the commands when the session connects or disconnects.
    /// </summary>
    /// <param name="sender">The session.</param>
    /// <param name="e">The name of the property that changed.</param>
    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Consoles.SeamlessSession.IsConnected))
        {
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>
    /// Lets the user move the bar with the name.
    /// </summary>
    /// <param name="sender">The name text.</param>
    /// <param name="e">The mouse data.</param>
    private void OnDragBar(object sender, MouseButtonEventArgs e) => DragMove();
}
