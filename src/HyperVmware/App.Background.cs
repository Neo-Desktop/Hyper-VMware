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

    /// <summary>The name part of the named event that finds a running instance in the same Windows session.</summary>
    private const string InstanceName = "HyperVmware-5A3C9E61";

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
    /// Makes sure that only one instance runs in the Windows session, and that it runs as administrator.
    /// </summary>
    /// <param name="options">The command line options.</param>
    /// <returns>True when this process must continue. False when this process must close.</returns>
    /// <remarks>
    /// The steps are:
    /// <list type="number">
    /// <item>When an instance runs, tell it to show its window, and close. The first instance can be hidden in the notification area.
    /// This step comes first, so that a second start does not show the administrator prompt.</item>
    /// <item>When this process is not elevated and <c>--no-elevate</c> is not given, start the application again as administrator, and close.
    /// When the user does not agree to the administrator prompt, continue without administrator rights.</item>
    /// <item>Claim the instance of the Windows session. When another instance started in the meantime, tell it to show its window, and close.</item>
    /// </list>
    /// </remarks>
    private bool StartSingleElevatedInstance(StartupOptions options)
    {
        if (SessionInstance.SignalExisting(InstanceName))
        {
            return false;
        }

        if (options.ShouldRequestElevation(ProcessElevation.IsElevated)
            && ProcessElevation.RelaunchElevated(options.ElevatedArguments()) == ElevationResult.Started)
        {
            return false;
        }

        return SessionInstance.TryClaim(InstanceName, out _instance);
    }

    /// <summary>
    /// Shows the main window when a second instance starts. See <see cref="StartSingleElevatedInstance"/>.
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
