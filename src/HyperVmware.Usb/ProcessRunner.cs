using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace HyperVmware.Usb;

/// <summary>
/// The result of a program that ran to its end.
/// </summary>
/// <param name="ExitCode">The exit code. Zero means success.</param>
/// <param name="Output">The standard output text. Empty for an elevated run, because Windows does not give it.</param>
/// <param name="Error">The standard error text. Empty for an elevated run.</param>
public sealed record ProcessResult(int ExitCode, string Output, string Error)
{
    /// <summary>True when <see cref="ExitCode"/> is zero.</summary>
    public bool Succeeded => ExitCode == 0;

    /// <summary>The error text, or the output text when the error text is empty. Trimmed.</summary>
    public string Message => (string.IsNullOrWhiteSpace(Error) ? Output : Error).Trim();
}

/// <summary>
/// Runs external programs. The interface lets the tests replace the programs.
/// </summary>
public interface IProcessRunner
{
    /// <summary>
    /// Runs a program and waits for its end.
    /// </summary>
    /// <param name="fileName">The program path or name.</param>
    /// <param name="arguments">The arguments. The runner quotes each argument.</param>
    /// <param name="standardInput">Text for the standard input, or null. Not used for an elevated run.</param>
    /// <param name="elevate">True to run the program as administrator. Windows can show a User Account Control prompt.</param>
    /// <param name="cancellationToken">Token to stop the wait. The program is stopped too.</param>
    /// <returns>The result.</returns>
    /// <exception cref="UsbPassthroughException">The program cannot start, or the user cancels the elevation prompt.</exception>
    Task<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string? standardInput = null,
        bool elevate = false,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Runs external programs with <see cref="Process"/>.
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    /// <summary>The Windows error code when the user cancels the User Account Control prompt.</summary>
    private const int ErrorCancelled = 1223;

    /// <inheritdoc />
    public async Task<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string? standardInput = null,
        bool elevate = false,
        CancellationToken cancellationToken = default)
    {
        ProcessStartInfo info = elevate
            ? new ProcessStartInfo(fileName) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }
            : new ProcessStartInfo(fileName)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = standardInput is not null,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

        if (elevate)
        {
            // ShellExecute does not use ArgumentList. Build the command line with the same quoting rules.
            info.Arguments = CommandLine.Join(arguments);
        }
        else
        {
            foreach (string argument in arguments)
            {
                info.ArgumentList.Add(argument);
            }
        }

        using var process = new Process { StartInfo = info };
        try
        {
            process.Start();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            throw new UsbPassthroughException("The administrator permission was not given. The operation did not start.", ex);
        }
        catch (Win32Exception ex)
        {
            throw new UsbPassthroughException($"Cannot start \"{fileName}\": {ex.Message}", ex);
        }

        using CancellationTokenRegistration registration = cancellationToken.Register(() => Kill(process));

        if (elevate)
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return new ProcessResult(process.ExitCode, string.Empty, string.Empty);
        }

        Task<string> output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        Task<string> error = process.StandardError.ReadToEndAsync(cancellationToken);
        if (standardInput is not null)
        {
            await process.StandardInput.WriteAsync(standardInput.AsMemory(), cancellationToken).ConfigureAwait(false);
            process.StandardInput.Close();
        }

        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        return new ProcessResult(process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
    }

    /// <summary>
    /// Stops a program and its child programs. Ignores the error when the program has stopped already.
    /// </summary>
    /// <param name="process">The program to stop.</param>
    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // The program stopped before the kill.
        }
    }
}

/// <summary>
/// Builds Windows command lines with the quoting rules of <c>CommandLineToArgvW</c>.
/// </summary>
public static class CommandLine
{
    /// <summary>
    /// Joins arguments into one command line. Quotes each argument that has a space, a tab or a quote mark.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The command line.</returns>
    public static string Join(IEnumerable<string> arguments)
    {
        var builder = new StringBuilder();
        foreach (string argument in arguments)
        {
            if (builder.Length > 0)
            {
                builder.Append(' ');
            }

            Append(builder, argument);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Adds one argument to a command line, with quotes when necessary.
    /// </summary>
    /// <param name="builder">The command line.</param>
    /// <param name="argument">The argument.</param>
    private static void Append(StringBuilder builder, string argument)
    {
        if (argument.Length > 0 && argument.AsSpan().IndexOfAny(" \t\n\v\"") < 0)
        {
            builder.Append(argument);
            return;
        }

        builder.Append('"');
        int backslashes = 0;
        foreach (char c in argument)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }

            if (c == '"')
            {
                // Double the backslashes before a quote mark, then escape the quote mark.
                builder.Append('\\', (backslashes * 2) + 1);
            }
            else
            {
                builder.Append('\\', backslashes);
            }

            backslashes = 0;
            builder.Append(c);
        }

        // Double the backslashes before the closing quote mark.
        builder.Append('\\', backslashes * 2);
        builder.Append('"');
    }
}
