using System.Runtime.Versioning;
using HyperVmware.Cli.Core;
using HyperVmware.Cli.Guest;
using HyperVmware.Cli.Wmi;
using HyperVmware.Services;
using HyperVmware.Services.Manage;
using HyperVmware.Services.Power;
using HyperVmware.Services.Snapshots;
using HyperVmware.Usb;

namespace HyperVmware.Cli;

/// <summary>
/// The entry point of hvrun. It connects the commands to the WMI services of Hyper-V,
/// the same services that the Hyper-VMware window uses.
/// </summary>
[SupportedOSPlatform("windows")]
public static class Program
{
    /// <summary>
    /// Runs one command line. Ctrl+C stops the command and gives exit code 1.
    /// </summary>
    /// <param name="args">The command line arguments.</param>
    /// <returns>The exit code. See <see cref="ExitCodes"/>.</returns>
    public static async Task<int> Main(string[] args)
    {
        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
        };

        var runner = new CliRunner(CreateServices, Console.Out, Console.Error);
        return await runner.RunAsync(args, stop.Token);
    }

    /// <summary>
    /// Makes the WMI services for one host.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    /// <returns>The services. They connect when they do their first operation.</returns>
    private static ICliServices CreateServices(HostConnection connection) =>
        new CliServices(
            new WmiHyperVService(connection),
            new WmiVmPowerService(connection),
            new WmiSnapshotService(connection),
            new WmiVmCloneService(connection),
            new WmiVmManageService(connection),
            new WmiGuestFileCopyService(connection),
            new WmiGuestInfoService(connection),
            new PowerShellDirectSessionService(connection, new ProcessRunner()));
}
