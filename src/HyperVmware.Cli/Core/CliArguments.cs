using System.Globalization;
using HyperVmware.Usb.Guest;

namespace HyperVmware.Cli.Core;

/// <summary>
/// The parsed command line of hvrun: the host flags, the command name and the command parameters.
/// The syntax follows vmrun:
/// <c>hvrun [-T hyperv] [-h HOST] [-u USER] [-p PASSWORD] [-gu USER] [-gp PASSWORD] [--timeout SECONDS] COMMAND [PARAMETERS]</c>.
/// </summary>
/// <remarks>
/// As in vmrun, <c>-h</c> is the host, not help. Use <c>help</c>, <c>--help</c> or <c>-?</c> for help.
/// When <c>-u</c> is given without <c>-p</c>, the password comes from the environment variable <see cref="PasswordVariable"/>,
/// so that the password does not have to be on the command line. <see cref="GuestPasswordVariable"/> does the same for <c>-gu</c>.
/// </remarks>
public sealed class CliArguments
{
    /// <summary>The environment variable that gives the password when <c>-p</c> is not on the command line.</summary>
    public const string PasswordVariable = "HVRUN_PASSWORD";

    /// <summary>The environment variable that gives the guest password when <c>-gp</c> is not on the command line.</summary>
    public const string GuestPasswordVariable = "HVRUN_GUEST_PASSWORD";

    /// <summary>The host types that <c>-T</c> accepts. Hyper-VMware only manages Hyper-V.</summary>
    private static readonly string[] HostTypes = ["hyperv", "hyper-v"];

    /// <summary>The words that ask for help.</summary>
    private static readonly string[] HelpWords = ["help", "--help", "-?", "/?"];

    private CliArguments(string? host, string? user, string? password, TimeSpan timeout, bool help, string? command, IReadOnlyList<string> parameters)
    {
        Host = host;
        User = user;
        Password = password;
        Timeout = timeout;
        Help = help;
        Command = command;
        Parameters = parameters;
    }

    /// <summary>The value of <c>-h</c>: the host name. Null for this computer.</summary>
    public string? Host { get; }

    /// <summary>The value of <c>-u</c>: the user name for a remote host. Null for the current user.</summary>
    public string? User { get; }

    /// <summary>The value of <c>-p</c>, or of <see cref="PasswordVariable"/> when <c>-u</c> is given without <c>-p</c>.</summary>
    public string? Password { get; }

    /// <summary>
    /// The guest account from <c>-gu</c>, with the password from <c>-gp</c> or <see cref="GuestPasswordVariable"/>.
    /// Null without <c>-gu</c>.
    /// </summary>
    public GuestCredential? GuestCredential { get; private init; }

    /// <summary>The value of <c>--timeout</c>: the maximum time that a command waits for a power state.</summary>
    public TimeSpan Timeout { get; }

    /// <summary>True when the user asked for help. <see cref="Command"/> is then the command to explain, or null.</summary>
    public bool Help { get; }

    /// <summary>The command name, for example "start". Null when the command line has no command.</summary>
    public string? Command { get; }

    /// <summary>The parameters that follow the command name.</summary>
    public IReadOnlyList<string> Parameters { get; }

    /// <summary>
    /// Parses the command line.
    /// </summary>
    /// <param name="args">The command line arguments, without the program name.</param>
    /// <param name="environment">Reads an environment variable. Null uses <see cref="Environment.GetEnvironmentVariable(string)"/>.</param>
    /// <returns>The parsed arguments.</returns>
    /// <exception cref="CliException">A flag is not known, or a flag has no value or a value that is not correct.</exception>
    public static CliArguments Parse(IReadOnlyList<string> args, Func<string, string?>? environment = null)
    {
        environment ??= Environment.GetEnvironmentVariable;
        string? host = null, user = null, password = null, guestUser = null, guestPassword = null;
        TimeSpan timeout = CliContext.DefaultTimeout;
        int i = 0;

        while (i < args.Count && args[i].StartsWith('-') && !IsHelpWord(args[i]))
        {
            string flag = args[i];
            string value = i + 1 < args.Count
                ? args[i + 1]
                : throw CliException.Usage($"The flag {flag} must have a value.");

            switch (flag)
            {
                case "-T":
                    if (!HostTypes.Contains(value, StringComparer.OrdinalIgnoreCase))
                    {
                        throw CliException.Usage($"The host type \"{value}\" is not supported. Use -T hyperv, or do not use -T.");
                    }

                    break;
                case "-h":
                    host = value;
                    break;
                case "-u":
                    user = value;
                    break;
                case "-p":
                    password = value;
                    break;
                case "-gu":
                    guestUser = value;
                    break;
                case "-gp":
                    guestPassword = value;
                    break;
                case "--timeout":
                    timeout = ParseTimeout(value);
                    break;
                default:
                    throw CliException.Usage($"The flag {flag} is not known.");
            }

            i += 2;
        }

        if (user is not null && password is null)
        {
            password = environment(PasswordVariable);
        }

        GuestCredential? guest = guestUser is null
            ? null
            : new GuestCredential(guestUser, guestPassword ?? environment(GuestPasswordVariable) ?? string.Empty);

        if (i < args.Count && IsHelpWord(args[i]))
        {
            return new CliArguments(host, user, password, timeout, true, i + 1 < args.Count ? args[i + 1] : null, []);
        }

        return i < args.Count
            ? new CliArguments(host, user, password, timeout, false, args[i], args.Skip(i + 1).ToArray()) { GuestCredential = guest }
            : new CliArguments(host, user, password, timeout, true, null, []);
    }

    /// <summary>
    /// Reads the value of <c>--timeout</c>.
    /// </summary>
    /// <param name="value">The number of seconds. Zero tells the command not to wait.</param>
    /// <returns>The time.</returns>
    /// <exception cref="CliException">The value is not a whole number from 0 to 86400.</exception>
    private static TimeSpan ParseTimeout(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) && seconds <= 86400
            ? TimeSpan.FromSeconds(seconds)
            : throw CliException.Usage("The value of --timeout must be a number of seconds from 0 to 86400.");

    /// <summary>
    /// Tells if an argument asks for help.
    /// </summary>
    /// <param name="arg">The argument.</param>
    /// <returns>True for help, --help, -? and /?.</returns>
    private static bool IsHelpWord(string arg) => HelpWords.Contains(arg, StringComparer.OrdinalIgnoreCase);
}
