using System.Net.Http;
using System.Windows;
using HyperVmware.Models;
using HyperVmware.Preferences;
using HyperVmware.Services.Updates;
using HyperVmware.Startup;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Preferences;
using HyperVmware.Views;

namespace HyperVmware;

/// <summary>
/// The part of the application for the preferences, the notification area icon and the automatic update check.
/// </summary>
public partial class App
{
    /// <summary>One HTTP client for the life of the process, as .NET recommends.</summary>
    private static readonly HttpClient Http = new();

    private TrayIcon? _tray;
    private SessionInstance? _instance;

    /// <summary>
    /// The preferences of the user. Before startup (and in the screenshot tool) the value keeps the defaults in memory.
    /// </summary>
    public static PreferencesController Preferences { get; private set; } = new(null, null, new ShellLauncher());

    /// <summary>
    /// Reads the preferences and makes the update service. Call this before the main window is made,
    /// because the window reads the hotkeys from the preferences.
    /// </summary>
    /// <param name="demo">True in demo mode: the preferences stay in memory.</param>
    private static void LoadPreferences(bool demo)
    {
        AppVersion version = AppVersion.FromAssembly(typeof(App).Assembly);
        var updates = new UpdateService(new GitHubReleaseClient(Http, version), version);
        Preferences = new PreferencesController(demo ? null : new PreferencesStore(), updates, new ShellLauncher());
    }

    /// <summary>
    /// Starts the background mode: the notification area icon, the hide-on-close rule and the end of the Windows session.
    /// </summary>
    /// <param name="window">The main window.</param>
    /// <param name="viewModel">The main view model.</param>
    /// <remarks>
    /// The icon uses Windows Forms. Windows Forms loads slowly, so the icon is made after the main window shows (see <see cref="ShowTrayIcon"/>).
    /// </remarks>
    private void StartBackgroundMode(MainWindow window, MainViewModel viewModel)
    {
        window.HideOnClose = () => TrayPolicy.HideOnClose(Preferences.Current, viewModel.VirtualMachines.Any(v => v.State == VmState.Running));
        window.HiddenToBackground += (_, _) => _tray?.TellAboutBackground();

        // When Windows signs out or shuts down, the window must close and not hide.
        SessionEnding += (_, _) => window.ExitApplication();
    }

    /// <summary>
    /// Makes the notification area icon. Call this after the main window shows.
    /// </summary>
    /// <param name="window">The main window.</param>
    /// <param name="viewModel">The main view model.</param>
    private void ShowTrayIcon(MainWindow window, MainViewModel viewModel)
    {
        _tray ??= new TrayIcon(window, viewModel, Preferences);
    }

    /// <summary>
    /// Runs the automatic update check when it is on and due, and shows the result when there is a newer build.
    /// Errors are ignored: the next start tries again.
    /// </summary>
    /// <param name="window">The main window.</param>
    /// <returns>A task that completes after the check.</returns>
    private static async Task CheckForUpdatesAtStartupAsync(MainWindow window)
    {
        UpdateOffer? offer = await Preferences.RunAutomaticCheckAsync(DateTimeOffset.UtcNow);
        if (offer is not null)
        {
            window.ShowUpdateOffer(offer);
        }
    }

    /// <summary>
    /// Shows the main window when a second instance starts. See <see cref="Program"/>.
    /// </summary>
    /// <param name="window">The main window.</param>
    private void ListenForSecondInstance(MainWindow window)
    {
        _instance?.ListenForShow(() => Dispatcher.BeginInvoke(window.ShowFromBackground));
    }

    /// <summary>
    /// Removes the notification area icon, so that no icon stays after the process ends, and closes the single instance event.
    /// </summary>
    private void StopBackgroundMode()
    {
        _tray?.Dispose();
        _tray = null;
        _instance?.Dispose();
        _instance = null;
    }
}
