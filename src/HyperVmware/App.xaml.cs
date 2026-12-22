using System.Windows;
using HyperVmware.Consoles;
using HyperVmware.Library;
using HyperVmware.Services;
using HyperVmware.Services.Hosts;
using HyperVmware.Services.Snapshots;
using HyperVmware.Startup;
using HyperVmware.Themes;
using HyperVmware.Usb;
using HyperVmware.ViewModels;
using HyperVmware.Views;

namespace HyperVmware;

/// <summary>
/// The application entry point. It reads the command line, makes the main window and connects to the hosts.
/// </summary>
/// <remarks>
/// Command line options:
/// <list type="bullet">
/// <item><c>--demo</c>: use sample data. Hyper-V is not necessary. The application does not ask for administrator rights.</item>
/// <item><c>--no-elevate</c>: do not ask for administrator rights. Without this option, the application starts itself again
/// as administrator, because Hyper-V needs administrator rights (or the "Hyper-V Administrators" group).</item>
/// <item><c>--no-splash</c>: do not show the splash screen.</item>
/// <item><c>--startup-trace</c>: write the duration of each startup step to <c>startup-trace.log</c> in the temporary folder.</item>
/// <item><c>--host NAME</c>: add the host NAME to the library, if it is not there. The library also has the saved hosts.
/// When the application already runs, a second start only shows the window of the running instance, and the option has no effect.</item>
/// <item><c>--provision-sharing FILE</c>: internal. The elevated helper for shared folders. It runs without a window.</item>
/// <item><c>--elevation-requested</c>: internal. It marks the process that the application started as administrator.</item>
/// </list>
/// </remarks>
public partial class App : Application
{
    private GuestAgentListener? _agentListener;
    private ThemeManager? _theme;
    private WindowsSystemThemeSource? _systemTheme;
    private SplashScreen? _splash;
    private bool _firstFrameDone;
    private readonly StartupTimeline _timeline;

    /// <summary>
    /// Makes the application without a splash screen and without a single instance claim. The screenshot tool uses this constructor.
    /// </summary>
    public App()
        : this(null, null, new StartupTimeline())
    {
    }

    /// <summary>
    /// Makes the application. <see cref="Program.Main"/> uses this constructor after the startup checks.
    /// </summary>
    /// <param name="instance">The single instance claim of this process, or null when there is none (demo mode).</param>
    /// <param name="splash">The splash screen that shows now, or null. The application closes it when the main window shows.</param>
    /// <param name="timeline">The startup steps that are recorded.</param>
    public App(SessionInstance? instance, SplashScreen? splash, StartupTimeline timeline)
    {
        _instance = instance;
        _splash = splash;
        _timeline = timeline;
    }

    /// <summary>The USB passthrough services. Set at startup, before the main window opens.</summary>
    public static UsbContext? Usb { get; private set; }

    /// <summary>
    /// Makes the network service for a host connection. The Virtual Network Editor uses it.
    /// The value is set at startup: the demo service with --demo, otherwise the WMI service.
    /// </summary>
    public static Func<HostConnection, INetworkService> NetworkServiceFactory { get; private set; } =
        _ => new DemoNetworkService();

    /// <summary>
    /// Makes the virtual SAN service for a host connection. The Virtual SAN Manager uses it.
    /// The value is set at startup: the demo service with --demo, otherwise the WMI service.
    /// </summary>
    public static Func<HostConnection, IVirtualSanService> VirtualSanServiceFactory { get; private set; } =
        _ => new DemoVirtualSanService();

    /// <summary>
    /// Adds the handlers for unexpected errors, reads the preferences, makes the main window, shows the window and connects to the saved hosts.
    /// After the first frame of the window, it closes the splash screen, makes the notification area icon and runs the automatic update check.
    /// <see cref="Program.Main"/> does the single instance and administrator checks before this method. Demo mode does not read or write the saved host list or the preferences,
    /// and does not check for updates automatically.
    /// </summary>
    /// <param name="e">The startup data, with the command line arguments.</param>
    protected override async void OnStartup(StartupEventArgs e)
    {
        InstallErrorHandlers();
        base.OnStartup(e);

        if (StartupOptions.ReadOption(e.Args, ShareProvisionRequest.CommandLineOption) is { } requestPath)
        {
            Shutdown(ShareProvisioner.RunFromFile(requestPath));
            return;
        }

        // Open submenus at the right and menus below their left edge, as in other Windows applications,
        // also when the Windows handedness setting is "Right-handed".
        StandardMenuPlacement.Apply();

        var options = new StartupOptions(e.Args);
        bool demo = options.Demo;
        string? host = options.Host;

        // Show the light or dark theme of Windows, and change it when the Windows setting changes.
        _systemTheme = new WindowsSystemThemeSource();
        _theme = new ThemeManager(this);
        _theme.Follow(_systemTheme);

        Func<HostConnection, IHyperVService> factory = demo
            ? c => new DemoHyperVService(c)
            : c => new WmiHyperVService(c);
        NetworkServiceFactory = demo
            ? _ => new DemoNetworkService()
            : c => new WmiNetworkService(c);
        VirtualSanServiceFactory = demo
            ? _ => new DemoVirtualSanService()
            : c => new WmiVirtualSanService(c);

        Func<HostConnection, IGuestAdditionsService> guestAdditionsFactory = demo
            ? _ => new DemoGuestAdditionsService()
            : c => new WmiGuestAdditionsService(c);

        Func<HostConnection, IGuestFileCopyService> fileCopyFactory = demo
            ? _ => new DemoGuestFileCopyService()
            : c => new WmiGuestFileCopyService(c);

        Func<HostConnection, ISharedFoldersService> sharedFoldersFactory = demo
            ? _ => new DemoSharedFoldersService()
            : c => c.IsLocal ? new LocalSharedFoldersService() : new RemoteHostSharedFoldersService(c.Host);

        _timeline.Mark("Theme and service factories");
        LoadPreferences(demo);
        IAutoProtectStore autoProtect = CreateAutoProtectStore(demo);
        var broker = new GuestAgentBroker();
        string? listenerProblem = demo ? null : StartAgentListener(broker);

        Usb = demo ? UsbContext.CreateDemo() : UsbContext.CreateDefault();
        IConsoleFactory consoles = demo ? new ThumbnailConsoleFactory() : new RdpConsoleFactory();
        Func<HostConnection, IVmInputService> inputs = demo
            ? _ => new DemoVmInputService()
            : c => new WmiVmInputService(c);
        // Demo mode keeps the library in memory, so that the sample folders do not go into the files of the user.
        ILibraryStore? library = demo ? new MemoryLibraryStore() : null;
        var prompt = new MessageBoxPrompt(() => MainWindow);
        var viewModel = new MainViewModel(
            factory,
            consoleFactory: consoles,
            inputFactory: inputs,
            libraryStore: library,
            hostStore: demo ? null : new HostListStore(),
            credentials: demo ? new MemoryCredentialStore() : new WindowsCredentialStore());
        viewModel.GuestAdditions = new GuestAdditionsViewModel(viewModel, guestAdditionsFactory, prompt);
        viewModel.Sharing = new SharingViewModel(
            viewModel, sharedFoldersFactory, fileCopyFactory, broker, listenerProblem, prompt, new SharingDialogs(() => MainWindow));
        _timeline.Mark("Services and view models");
        var window = new MainWindow(viewModel);
        MainWindow = window;
        _timeline.Mark("Main window made");
        StartBackgroundMode(window, viewModel);
        StartAutoProtect(autoProtect, viewModel);
        StartPowerOffMonitor(demo, window, viewModel);
        ListenForSecondInstance(window);
        window.ContentRendered += (_, _) => OnFirstFrame(window, viewModel, demo, options.StartupTrace);
        window.Show();

        await viewModel.LoadHostsAsync(host);
        _timeline.Mark("Hosts connected");
        WriteStartupTrace(options.StartupTrace);
        if (demo && viewModel.FindHost(HostConnection.Local.Host) is { IsConnected: true } local)
        {
            DemoLibrary.Seed(local.Library, local.VirtualMachines);
        }
    }

    /// <summary>
    /// Runs one time, after the main window draws its first frame. It closes the splash screen, then does the startup work
    /// that the window does not need: the notification area icon and the automatic update check.
    /// </summary>
    /// <param name="window">The main window.</param>
    /// <param name="viewModel">The main view model.</param>
    /// <param name="demo">True in demo mode: there is no automatic update check.</param>
    /// <param name="trace">True with <c>--startup-trace</c>.</param>
    private async void OnFirstFrame(MainWindow window, MainViewModel viewModel, bool demo, bool trace)
    {
        if (_firstFrameDone)
        {
            return;
        }

        _firstFrameDone = true;
        _timeline.Mark("Main window first frame");
        CloseSplash();
        WriteStartupTrace(trace);

        // Let the window handle input first. The icon and the update check run when the window is idle.
        await Dispatcher.InvokeAsync(() => ShowTrayIcon(window, viewModel), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        if (!demo)
        {
            await CheckForUpdatesAtStartupAsync(window);
        }
    }

    /// <summary>
    /// Closes the splash screen with a short fade, when it shows.
    /// </summary>
    private void CloseSplash()
    {
        _splash?.Close(TimeSpan.FromMilliseconds(200));
        _splash = null;
    }

    /// <summary>
    /// Writes the recorded startup steps to <c>startup-trace.log</c> in the temporary folder, when <c>--startup-trace</c> is given.
    /// An error is ignored, because the trace is only for diagnosis.
    /// </summary>
    /// <param name="trace">True with <c>--startup-trace</c>.</param>
    private void WriteStartupTrace(bool trace)
    {
        if (!trace)
        {
            return;
        }

        try
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "startup-trace.log"), _timeline.Format());
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            // The trace is only for diagnosis.
        }
    }

    /// <summary>
    /// Stops the guest agent listener, removes the notification area icon and stops to follow the Windows theme.
    /// </summary>
    /// <param name="e">The exit data.</param>
    protected override void OnExit(ExitEventArgs e)
    {
        StopBackgroundMode();
        StopAutoProtect();
        _agentListener?.Dispose();
        _theme?.Dispose();
        _systemTheme?.Dispose();
        base.OnExit(e);
    }

    /// <summary>
    /// Starts the listener for the guest agents of the virtual machines on this computer.
    /// </summary>
    /// <param name="broker">The broker for the guest sessions.</param>
    /// <returns>The reason why the listener does not run, or null when it runs.</returns>
    private string? StartAgentListener(GuestAgentBroker broker)
    {
        _agentListener = new GuestAgentListener(broker);
        _agentListener.Start();
        return _agentListener.Problem;
    }
}
