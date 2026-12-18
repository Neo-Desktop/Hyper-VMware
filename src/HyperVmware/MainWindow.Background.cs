using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using HyperVmware.Preferences;
using HyperVmware.Services.Updates;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Preferences;
using HyperVmware.Views;
using HyperVmware.Views.Preferences;

namespace HyperVmware;

/// <summary>
/// The part of the main window for Edit > Preferences, the Help menu, the hotkeys and the background mode
/// (the window hides in the notification area instead of closing).
/// </summary>
public partial class MainWindow
{
    private KeyBinding? _fullScreenBinding;
    private bool _exitRequested;

    /// <summary>
    /// Tells if the close button must hide the window instead of closing the application. Null always closes.
    /// The application sets it at startup. The screenshot tool does not set it.
    /// </summary>
    public Func<bool>? HideOnClose { get; set; }

    /// <summary>
    /// Occurs after the window hides in the background. The notification area icon tells the user about it.
    /// </summary>
    public event EventHandler? HiddenToBackground;

    /// <summary>
    /// Shows the window again after it was hidden or minimized, and brings it to the front.
    /// </summary>
    public void ShowFromBackground()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    /// <summary>
    /// Shows the window and opens the tab of a virtual machine.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    public void OpenVmFromBackground(VmItemViewModel vm)
    {
        ShowFromBackground();
        _viewModel.SelectedVm = vm;
        _viewModel.OpenVmCommand.Execute(vm);
    }

    /// <summary>
    /// Closes the window and the application, also when the background mode is on.
    /// </summary>
    public void ExitApplication()
    {
        _exitRequested = true;
        Close();
    }

    /// <summary>
    /// Shows the window and the Edit > Preferences dialog.
    /// </summary>
    /// <param name="page">The page to show first, for example <see cref="PreferencesViewModel.UpdatesPage"/>.</param>
    public void ShowPreferences(int page = PreferencesViewModel.WorkspacePage)
    {
        ShowFromBackground();
        new PreferencesDialog(new PreferencesViewModel(App.Preferences, page)) { Owner = this }.ShowDialog();
    }

    /// <summary>
    /// Shows the window and the "Software Updates" dialog, and starts a check.
    /// </summary>
    public void ShowUpdateCheck()
    {
        ShowFromBackground();
        var check = new UpdateCheckViewModel(App.Preferences);
        var dialog = new UpdateDialog(check) { Owner = this };
        _ = check.CheckAsync();
        dialog.ShowDialog();
    }

    /// <summary>
    /// Shows the "Software Updates" dialog with an offer from the automatic check. The dialog does not block the window.
    /// </summary>
    /// <param name="offer">The newer build.</param>
    public void ShowUpdateOffer(UpdateOffer offer)
    {
        if (!IsVisible)
        {
            return;
        }

        new UpdateDialog(new UpdateCheckViewModel(App.Preferences, offer: offer)) { Owner = this }.Show();
    }

    /// <summary>
    /// Adds the shortcuts of the preferences and the Help menu, and the hotkeys from the preferences.
    /// The constructor calls this method.
    /// </summary>
    private void InitializePreferences()
    {
        InputBindings.Add(new KeyBinding(new RelayCommand(_ => ShowPreferences()), Key.P, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new RelayCommand(_ => OpenHelpTopics()), Key.F1, ModifierKeys.None));
        ApplyHotkeys();

        PreferencesController preferences = App.Preferences;
        preferences.Changed += OnPreferencesChanged;
        Closed += (_, _) => preferences.Changed -= OnPreferencesChanged;
    }

    /// <summary>
    /// Applies the hotkeys again after a change of the preferences.
    /// </summary>
    /// <param name="sender">The preferences.</param>
    /// <param name="e">Not used.</param>
    private void OnPreferencesChanged(object? sender, EventArgs e) => ApplyHotkeys();

    /// <summary>
    /// Sets the full screen hotkey (the hotkey combination and Enter) and its text in the VM menu.
    /// </summary>
    /// <remarks>
    /// <see cref="HotkeyModifiers"/> has the same values as the WPF <see cref="ModifierKeys"/>, so a cast changes one to the other.
    /// </remarks>
    private void ApplyHotkeys()
    {
        HotkeyModifiers modifiers = App.Preferences.Current.HotkeyModifiers;
        if (_fullScreenBinding is not null)
        {
            InputBindings.Remove(_fullScreenBinding);
        }

        _fullScreenBinding = new KeyBinding { Key = Key.Enter, Modifiers = (ModifierKeys)modifiers };
        BindingOperations.SetBinding(
            _fullScreenBinding,
            InputBinding.CommandProperty,
            new Binding("SelectedVm.Console.FullScreenCommand") { Source = _viewModel });
        InputBindings.Add(_fullScreenBinding);
        FullScreenMenuItem.InputGestureText = Hotkeys.FullScreenText(modifiers);
    }

    /// <summary>
    /// Hides the window instead of closing it when the background mode is on, or else stops the view model.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The close data.</param>
    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (!_exitRequested && HideOnClose?.Invoke() == true)
        {
            e.Cancel = true;
            Hide();
            HiddenToBackground?.Invoke(this, EventArgs.Empty);
            return;
        }

        _viewModel.Shutdown();
    }

    /// <summary>Opens the Edit > Preferences dialog.</summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnPreferencesClick(object sender, RoutedEventArgs e) => ShowPreferences();

    /// <summary>Opens the user guide in the web browser.</summary>
    private void OpenHelpTopics() => App.Preferences.Launcher.Open(ProjectLinks.Doc("USER-GUIDE.md"));

    /// <summary>Opens the user guide in the web browser.</summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnHelpTopicsClick(object sender, RoutedEventArgs e) => OpenHelpTopics();

    /// <summary>Opens the documentation folder in the web browser.</summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnOnlineDocsClick(object sender, RoutedEventArgs e) => App.Preferences.Launcher.Open(ProjectLinks.Documentation);

    /// <summary>Opens the Releases page in the web browser.</summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnReleaseNotesClick(object sender, RoutedEventArgs e) => App.Preferences.Launcher.Open(ProjectLinks.Releases);

    /// <summary>Shows the list of keyboard shortcuts.</summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnKeyboardShortcutsClick(object sender, RoutedEventArgs e) =>
        new KeyboardShortcutsDialog(App.Preferences.Current.HotkeyModifiers) { Owner = this }.ShowDialog();

    /// <summary>Shows the "Software Updates" dialog and starts a check.</summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnCheckForUpdatesClick(object sender, RoutedEventArgs e) => ShowUpdateCheck();

    /// <summary>
    /// Opens a new issue on GitHub with the build data. The user writes the problem and sends the issue in the web browser.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnReportProblemClick(object sender, RoutedEventArgs e) =>
        App.Preferences.Launcher.Open(ProjectLinks.NewIssue(string.Empty, CurrentBuild().ToIssueBody()));

    /// <summary>
    /// Opens the folder with the preferences, the saved hosts and the library in File Explorer.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnOpenSettingsFolderClick(object sender, RoutedEventArgs e)
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperVmware");
        Directory.CreateDirectory(folder);
        App.Preferences.Launcher.Open(folder);
    }

    /// <summary>Shows the About box.</summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnAboutClick(object sender, RoutedEventArgs e) =>
        new AboutDialog(CurrentBuild(), App.Preferences.Launcher) { Owner = this }.ShowDialog();

    /// <summary>
    /// Gives the build data of the running application.
    /// </summary>
    /// <returns>The data.</returns>
    private static BuildInfo CurrentBuild() =>
        BuildInfo.ForCurrentProcess(App.Preferences.Updates?.Current ?? AppVersion.FromAssembly(typeof(App).Assembly));
}
