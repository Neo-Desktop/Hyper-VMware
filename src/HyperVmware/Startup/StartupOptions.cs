namespace HyperVmware.Startup;

/// <summary>
/// The command line options of the application, and the rules that use them at startup.
/// This class does not use WPF or Windows APIs, so that the unit tests can run on Linux.
/// </summary>
/// <remarks>
/// Command line options:
/// <list type="bullet">
/// <item><c>--demo</c>: use sample data. Hyper-V is not necessary. The application does not ask for administrator rights.</item>
/// <item><c>--host NAME</c>: add the host NAME to the library, if it is not there.</item>
/// <item><c>--no-elevate</c>: do not ask for administrator rights. The application runs with the rights of the user.</item>
/// <item><c>--no-splash</c>: do not show the splash screen.</item>
/// <item><c>--startup-trace</c>: write the duration of each startup step to a log file. See <see cref="StartupTimeline"/>.</item>
/// <item><c>--elevation-requested</c>: internal. The application adds it when it starts itself again as administrator,
/// so that it does not ask two times.</item>
/// </list>
/// </remarks>
public sealed class StartupOptions
{
    /// <summary>The option that starts the application with sample data.</summary>
    public const string DemoOption = "--demo";

    /// <summary>The option that adds a host to the library.</summary>
    public const string HostOption = "--host";

    /// <summary>The option that stops the request for administrator rights.</summary>
    public const string NoElevateOption = "--no-elevate";

    /// <summary>The internal option that marks a process that the application started as administrator.</summary>
    public const string ElevationRequestedOption = "--elevation-requested";

    /// <summary>The option that stops the splash screen.</summary>
    public const string NoSplashOption = "--no-splash";

    /// <summary>The option that writes the duration of each startup step to a log file.</summary>
    public const string StartupTraceOption = "--startup-trace";

    private readonly string[] _args;

    /// <summary>
    /// Makes the options from the command line arguments.
    /// </summary>
    /// <param name="args">The command line arguments, without the program name.</param>
    public StartupOptions(IReadOnlyList<string> args)
    {
        _args = args.ToArray();
        Demo = HasFlag(_args, DemoOption);
        NoElevate = HasFlag(_args, NoElevateOption);
        ElevationRequested = HasFlag(_args, ElevationRequestedOption);
        Host = ReadOption(_args, HostOption);
        NoSplash = HasFlag(_args, NoSplashOption);
        StartupTrace = HasFlag(_args, StartupTraceOption);
    }

    /// <summary>True with <c>--demo</c>.</summary>
    public bool Demo { get; }

    /// <summary>True with <c>--no-elevate</c>.</summary>
    public bool NoElevate { get; }

    /// <summary>True with <c>--elevation-requested</c>: this process was started as administrator by the application.</summary>
    public bool ElevationRequested { get; }

    /// <summary>True with <c>--no-splash</c>.</summary>
    public bool NoSplash { get; }

    /// <summary>True with <c>--startup-trace</c>.</summary>
    public bool StartupTrace { get; }

    /// <summary>The value of <c>--host</c>, or null when the option is not there.</summary>
    public string? Host { get; }

    /// <summary>
    /// Tells if the application must start itself again as administrator.
    /// </summary>
    /// <param name="isElevated">True when this process already runs as administrator.</param>
    /// <returns>
    /// True when the process is not elevated, and <c>--demo</c>, <c>--no-elevate</c> and <c>--elevation-requested</c> are not there.
    /// </returns>
    public bool ShouldRequestElevation(bool isElevated) =>
        !isElevated && !Demo && !NoElevate && !ElevationRequested;

    /// <summary>
    /// Gives the arguments for the elevated process: all arguments of this process, then <c>--elevation-requested</c>.
    /// </summary>
    /// <returns>The arguments, in order.</returns>
    public IReadOnlyList<string> ElevatedArguments() =>
        ElevationRequested ? _args : [.. _args, ElevationRequestedOption];

    /// <summary>
    /// Gets the value that follows an option on the command line. The option name is not case-sensitive.
    /// </summary>
    /// <param name="args">The command line arguments.</param>
    /// <param name="name">The option name, for example "--host".</param>
    /// <returns>The value, or null when the option is not there or has no value.</returns>
    public static string? ReadOption(IReadOnlyList<string> args, string name)
    {
        for (int i = 0; i < args.Count - 1; i++)
        {
            if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }

    /// <summary>
    /// Tells if a flag is on the command line. The flag name is not case-sensitive.
    /// </summary>
    /// <param name="args">The command line arguments.</param>
    /// <param name="name">The flag name, for example "--demo".</param>
    /// <returns>True when the flag is there.</returns>
    private static bool HasFlag(string[] args, string name) =>
        Array.Exists(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
}
