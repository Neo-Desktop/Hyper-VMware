namespace HyperVmware.Cli.Core;

/// <summary>
/// The exit codes of hvrun.
/// </summary>
public static class ExitCodes
{
    /// <summary>The command completed.</summary>
    public const int Success = 0;

    /// <summary>The command started but failed, for example because the host refused the operation.</summary>
    public const int Failure = 1;

    /// <summary>The command line is not correct. The command did not start.</summary>
    public const int Usage = 2;
}

/// <summary>
/// An error that hvrun shows to the user as one line of text, without a stack trace.
/// </summary>
public sealed class CliException : Exception
{
    /// <summary>
    /// Makes the error.
    /// </summary>
    /// <param name="message">The text for the user.</param>
    /// <param name="exitCode">The exit code of the process. See <see cref="ExitCodes"/>.</param>
    public CliException(string message, int exitCode = ExitCodes.Failure)
        : base(message)
    {
        ExitCode = exitCode;
    }

    /// <summary>The exit code of the process.</summary>
    public int ExitCode { get; }

    /// <summary>
    /// Makes an error for a command line that is not correct.
    /// </summary>
    /// <param name="message">The text for the user.</param>
    /// <returns>The error, with the exit code <see cref="ExitCodes.Usage"/>.</returns>
    public static CliException Usage(string message) => new(message, ExitCodes.Usage);
}
