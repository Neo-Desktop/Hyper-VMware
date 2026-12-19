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
    /// Adds the handlers for unexpected errors, starts the application as administrator when necessary, reads the preferences, makes the main window and the
    /// notification area icon, shows the window, connects to the saved hosts and runs the automatic update check. Demo mode does not read or write the saved host list or the preferences,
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

        var options = new StartupOptions(e.Args);
        bool demo = options.Demo;
        string? host = options.Host;

        // Demo mode can run next to the real application. Otherwise a second start shows the window of the first instance.
        // The application starts itself again as administrator, unless --no-elevate is given.
        if (!demo && !StartSingleElevatedInstance(options))
        {
            Shutdown(0);
            return;
        }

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
        var window = new MainWindow(viewModel);
        MainWindow = window;
        StartBackgroundMode(window, viewModel);
        StartAutoProtect(autoProtect, viewModel);
        ListenForSecondInstance(window);
        window.Show();

        await viewModel.LoadHostsAsync(host);
        if (demo && viewModel.FindHost(HostConnection.Local.Host) is { IsConnected: true } local)
        {
            DemoLibrary.Seed(local.Library, local.VirtualMachines);
        }

        if (!demo)
        {
            await CheckForUpdatesAtStartupAsync(window);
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
