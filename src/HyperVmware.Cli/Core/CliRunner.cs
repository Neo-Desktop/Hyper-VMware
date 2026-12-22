using HyperVmware.Cli.Commands;
using HyperVmware.Services;

namespace HyperVmware.Cli.Core;

/// <summary>
/// Runs one hvrun command line: parses it, connects to the host, runs the command and gives the exit code.
/// Errors go to the error stream as one line that starts with "Error: ", as in vmrun.
/// This class does not use WMI, so that the tests can run it with fake services on all computers.
/// </summary>
public sealed class CliRunner
{
    private readonly Func<HostConnection, ICliServices> _servicesFactory;
    private readonly TextWriter _out;
    private readonly TextWriter _error;
    private readonly Func<string, string?>? _environment;

    /// <summary>
    /// Makes the runner.
    /// </summary>
    /// <param name="servicesFactory">Makes the host services for a host. The runner connects them.</param>
    /// <param name="output">The standard output.</param>
    /// <param name="error">The standard error.</param>
    /// <param name="environment">Reads an environment variable. Null uses the environment of the process.</param>
    public CliRunner(Func<HostConnection, ICliServices> servicesFactory, TextWriter output, TextWriter error, Func<string, string?>? environment = null)
    {
        _servicesFactory = servicesFactory;
        _out = output;
        _error = error;
        _environment = environment;
    }

    /// <summary>The time between two state reads while a command waits. The tests make it short.</summary>
    public TimeSpan PollInterval { get; init; } = CliContext.DefaultPollInterval;

    /// <summary>
    /// Runs a command line.
    /// </summary>
    /// <param name="args">The command line arguments, without the program name.</param>
    /// <param name="cancellationToken">Token to stop the command.</param>
    /// <returns>The exit code. See <see cref="ExitCodes"/>.</returns>
    public async Task<int> RunAsync(IReadOnlyList<string> args, CancellationToken cancellationToken = default)
    {
        try
        {
            CliArguments parsed = CliArguments.Parse(args, _environment);
            if (parsed.Help)
            {
                HelpText.Write(_out, parsed.Command);
                return args.Count == 0 ? ExitCodes.Usage : ExitCodes.Success;
            }

            CliCommand command = CommandCatalog.Find(parsed.Command!)
                ?? throw CliException.Usage($"The command \"{parsed.Command}\" is not known. Use \"hvrun help\" to see the commands.");

            ICliServices services = _servicesFactory(new HostConnection(parsed.Host ?? "localhost", parsed.User, parsed.Password));
            await services.Inventory.ConnectAsync(cancellationToken);

            var context = new CliContext(services, _out, _error)
            {
                PollInterval = PollInterval,
                Timeout = parsed.Timeout,
                GuestCredential = parsed.GuestCredential,
                CancellationToken = cancellationToken,
            };
            await command.RunAsync(context, parsed.Parameters);
            return ExitCodes.Success;
        }
        catch (CliException ex)
        {
            _error.WriteLine($"Error: {ex.Message}");
            return ex.ExitCode;
        }
        catch (Exception ex) when (ex is HyperVServiceException or IOException or UnauthorizedAccessException)
        {
            _error.WriteLine($"Error: {ex.Message}");
            return ExitCodes.Failure;
        }
        catch (OperationCanceledException)
        {
            _error.WriteLine("Error: The command was stopped.");
            return ExitCodes.Failure;
        }
    }
}
