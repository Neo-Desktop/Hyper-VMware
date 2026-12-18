using System.IO;
using System.Net.Http;
using System.Windows;
using HyperVmware.Models;
using HyperVmware.Preferences;
using HyperVmware.Services.Updates;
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

    /// <summary>The name part of the named objects that find a running instance in the same Windows session.</summary>
    private const string InstanceName = "HyperVmware-5A3C9E61";

    private TrayIcon? _tray;
    private Mutex? _instanceMutex;
    private EventWaitHandle? _showEvent;
    private RegisteredWaitHandle? _showWait;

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
    private void StartBackgroundMode(MainWindow window, MainViewModel viewModel)
    {
        _tray = new TrayIcon(window, viewModel, Preferences);
        window.HideOnClose = () => TrayPolicy.HideOnClose(Preferences.Current, viewModel.VirtualMachines.Any(v => v.State == VmState.Running));
        window.HiddenToBackground += (_, _) => _tray?.TellAboutBackground();

        // When Windows signs out or shuts down, the window must close and not hide.
        SessionEnding += (_, _) => window.ExitApplication();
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
    /// Makes sure that only one instance runs in the Windows session. A second instance tells the first instance to show
    /// its window, because the first instance can be hidden in the notification area.
    /// </summary>
    /// <returns>True when this is the only instance. False when another instance runs; then this instance must close.</returns>
    /// <remarks>
    /// When the named objects cannot be opened (for example, the other instance runs with other permissions),
    /// the method returns true, so that the application can start.
    /// </remarks>
    private bool ClaimSingleInstance()
    {
        try
        {
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{InstanceName}-show");
            _instanceMutex = new Mutex(initiallyOwned: true, $@"Local\{InstanceName}", out bool createdNew);
            if (createdNew)
            {
                return true;
            }

            _showEvent.Set();
            _instanceMutex.Dispose();
            _instanceMutex = null;
            return false;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or WaitHandleCannotBeOpenedException or IOException)
        {
            return true;
        }
    }

    /// <summary>
    /// Shows the main window when a second instance starts. See <see cref="ClaimSingleInstance"/>.
    /// </summary>
    /// <param name="window">The main window.</param>
    private void ListenForSecondInstance(MainWindow window)
    {
        if (_instanceMutex is null || _showEvent is null)
        {
            return;
        }

        _showWait = ThreadPool.RegisterWaitForSingleObject(
            _showEvent,
            (_, _) => Dispatcher.BeginInvoke(window.ShowFromBackground),
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);
    }

    /// <summary>
    /// Removes the notification area icon, so that no icon stays after the process ends, and frees the single instance objects.
    /// </summary>
    private void StopBackgroundMode()
    {
        _tray?.Dispose();
        _tray = null;
        _showWait?.Unregister(null);
        _showEvent?.Dispose();
        if (_instanceMutex is not null)
        {
            try
            {
                _instanceMutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // The mutex is not owned by this thread. Dispose frees it.
            }

            _instanceMutex.Dispose();
        }
    }
}
