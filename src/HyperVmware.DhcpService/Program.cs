using System.Runtime.Versioning;
using System.ServiceProcess;
using HyperVmware.Networking.Dhcp;

namespace HyperVmware.DhcpService;

/// <summary>
/// The entry point. Windows starts the program as a service. With the argument "console", the program runs in
/// the terminal until Ctrl+C, and writes the log to the terminal and to the log file.
/// </summary>
internal static class Program
{
    /// <summary>
    /// Starts the service or the console mode.
    /// </summary>
    /// <param name="args">"console" to run in the terminal. An optional second argument is the folder of the configuration.</param>
    /// <returns>The exit code.</returns>
    public static async Task<int> Main(string[] args)
    {
        string folder = args.Length > 1 ? args[1] : DhcpServiceConfig.DefaultFolder();
        bool console = args.Length > 0 && args[0].Equals("console", StringComparison.OrdinalIgnoreCase);

        if (!console && OperatingSystem.IsWindows())
        {
            RunService(folder);
            return 0;
        }

        Directory.CreateDirectory(folder);
        var log = new ServiceLog(folder);
        await using var host = new DhcpHost(folder, DhcpHostOptions.Default, log);
        await host.StartAsync();
        log.Write($"The DHCP service runs. The configuration is in {folder}. Press Ctrl+C to stop.");

        var done = new TaskCompletionSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            done.TrySetResult();
        };
        await done.Task;
        return 0;
    }

    /// <summary>
    /// Runs the program as a Windows service.
    /// </summary>
    /// <param name="folder">The folder of the configuration.</param>
    [SupportedOSPlatform("windows")]
    private static void RunService(string folder) => ServiceBase.Run(new DhcpWindowsService(folder));
}

/// <summary>
/// The Windows service wrapper of <see cref="DhcpHost"/>.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class DhcpWindowsService : ServiceBase
{
    private readonly string _folder;
    private DhcpHost? _host;

    /// <summary>
    /// Makes the service.
    /// </summary>
    /// <param name="folder">The folder of the configuration, the leases and the log.</param>
    public DhcpWindowsService(string folder)
    {
        _folder = folder;
        ServiceName = DhcpServiceConfig.ServiceName;
        CanStop = true;
        CanShutdown = true;
    }

    /// <summary>
    /// Starts the listeners. Windows waits until the method returns.
    /// </summary>
    /// <param name="args">Not used.</param>
    protected override void OnStart(string[] args)
    {
        Directory.CreateDirectory(_folder);
        var log = new ServiceLog(_folder);
        _host = new DhcpHost(_folder, DhcpHostOptions.Default, log);
        _host.StartAsync().GetAwaiter().GetResult();
        log.Write("The DHCP service started.");
    }

    /// <summary>
    /// Stops the listeners and saves the leases.
    /// </summary>
    protected override void OnStop()
    {
        _host?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _host = null;
    }

    /// <summary>
    /// Saves the leases when Windows shuts down.
    /// </summary>
    protected override void OnShutdown() => OnStop();
}
