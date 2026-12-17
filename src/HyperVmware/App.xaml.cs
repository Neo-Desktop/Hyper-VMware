using System.Windows;
using HyperVmware.Consoles;
using HyperVmware.Services;
using HyperVmware.Services.Hosts;
using HyperVmware.ViewModels;
using HyperVmware.Views;

namespace HyperVmware;

/// <summary>
/// The application entry point. It reads the command line, makes the main window and connects to the hosts.
/// </summary>
/// <remarks>
/// Command line options:
/// <list type="bullet">
/// <item><c>--demo</c>: use sample data. Hyper-V is not necessary.</item>
/// <item><c>--host NAME</c>: add the host NAME to the library, if it is not there. The library also has the saved hosts.</item>
/// </list>
/// </remarks>
public partial class App : Application
{
    /// <summary>
    /// Makes the network service for a host connection. The Virtual Network Editor uses it.
    /// The value is set at startup: the demo service with --demo, otherwise the WMI service.
    /// </summary>
    public static Func<HostConnection, INetworkService> NetworkServiceFactory { get; private set; } =
        _ => new DemoNetworkService();

    /// <summary>
    /// Makes the main window, shows it and connects to the saved hosts. Demo mode does not read or write the saved host list.
    /// </summary>
    /// <param name="e">The startup data, with the command line arguments.</param>
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool demo = e.Args.Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase));
        string? host = ReadOption(e.Args, "--host");

        Func<HostConnection, IHyperVService> factory = demo
            ? c => new DemoHyperVService(c)
            : c => new WmiHyperVService(c);
        NetworkServiceFactory = demo
            ? _ => new DemoNetworkService()
            : c => new WmiNetworkService(c);

        Func<HostConnection, IGuestAdditionsService> guestAdditionsFactory = demo
            ? _ => new DemoGuestAdditionsService()
            : c => new WmiGuestAdditionsService(c);

        IConsoleFactory consoles = demo ? new ThumbnailConsoleFactory() : new RdpConsoleFactory();
        var viewModel = new MainViewModel(
            factory,
            consoleFactory: consoles,
            hostStore: demo ? null : new HostListStore(),
            credentials: demo ? new MemoryCredentialStore() : new WindowsCredentialStore());
        viewModel.GuestAdditions = new GuestAdditionsViewModel(
            viewModel, guestAdditionsFactory, new MessageBoxPrompt(() => MainWindow));
        var window = new MainWindow(viewModel);
        MainWindow = window;
        window.Show();

        await viewModel.LoadHostsAsync(host);
    }

    /// <summary>
    /// Gets the value that follows an option on the command line.
    /// </summary>
    /// <param name="args">The command line arguments.</param>
    /// <param name="name">The option name, for example "--host".</param>
    /// <returns>The value, or null when the option is not there.</returns>
    private static string? ReadOption(string[] args, string name)
    {
        int index = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
