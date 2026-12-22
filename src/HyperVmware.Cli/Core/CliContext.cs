using HyperVmware.Usb.Guest;

namespace HyperVmware.Cli.Core;

/// <summary>
/// The data that a command uses while it runs: the host services, the output streams and the wait settings.
/// </summary>
public sealed class CliContext
{
    /// <summary>The time between two state reads while a command waits for a power state. The default is one second.</summary>
    public static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(1);

    /// <summary>The maximum time that a command waits for a power state. The default is five minutes.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Makes the context.
    /// </summary>
    /// <param name="services">The connected host services.</param>
    /// <param name="output">The standard output. Results go here.</param>
    /// <param name="error">The standard error. Error messages go here.</param>
    public CliContext(ICliServices services, TextWriter output, TextWriter error)
    {
        Services = services;
        Out = output;
        Error = error;
    }

    /// <summary>The host services.</summary>
    public ICliServices Services { get; }

    /// <summary>The standard output.</summary>
    public TextWriter Out { get; }

    /// <summary>The standard error.</summary>
    public TextWriter Error { get; }

    /// <summary>The time between two state reads while a command waits for a power state.</summary>
    public TimeSpan PollInterval { get; init; } = DefaultPollInterval;

    /// <summary>
    /// The maximum time that a command waits for a power state. <see cref="TimeSpan.Zero"/> tells the command not to wait
    /// after the host accepted the operation.
    /// </summary>
    public TimeSpan Timeout { get; init; } = DefaultTimeout;

    /// <summary>The guest account from <c>-gu</c> and <c>-gp</c>, or null when the command line has no guest account.</summary>
    public GuestCredential? GuestCredential { get; init; }

    /// <summary>
    /// The time limit for a wait that the command cannot skip. It is <see cref="Timeout"/>, or <see cref="DefaultTimeout"/>
    /// when <see cref="Timeout"/> is zero.
    /// </summary>
    public TimeSpan RequiredWait => Timeout > TimeSpan.Zero ? Timeout : DefaultTimeout;

    /// <summary>The token that stops the command, for example when the user pushes Ctrl+C.</summary>
    public CancellationToken CancellationToken { get; init; }
}
