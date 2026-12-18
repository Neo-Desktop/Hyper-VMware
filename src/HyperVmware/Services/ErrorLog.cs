using System.IO;
using System.Text;

namespace HyperVmware.Services;

/// <summary>
/// Writes unexpected errors, with their stack traces, to text files. There is one file for each day,
/// for example <c>errors-2026-12-18.log</c>. The log keeps only the newest <see cref="KeepFiles"/> files.
/// </summary>
/// <remarks>
/// The default folder is <c>%LOCALAPPDATA%\HyperVmware\Logs</c>. The log does not use WPF types, so that the unit tests run on each platform.
/// A failure to write the log does not throw, because the log is used while the application handles another error.
/// </remarks>
public sealed class ErrorLog
{
    /// <summary>The maximum number of log files that the folder keeps.</summary>
    public const int KeepFiles = 10;

    private const string FilePrefix = "errors-";
    private const string FileExtension = ".log";

    private readonly Func<DateTimeOffset> _clock;
    private readonly string _version;
    private readonly object _gate = new();

    /// <summary>
    /// Makes a log that writes to a folder. The folder is made at the first write.
    /// </summary>
    /// <param name="folder">The folder of the log files.</param>
    /// <param name="version">The application version, which goes into each entry.</param>
    /// <param name="clock">Gives the current time. Null for the system clock.</param>
    public ErrorLog(string folder, string version, Func<DateTimeOffset>? clock = null)
    {
        Folder = folder;
        _version = version;
        _clock = clock ?? (() => DateTimeOffset.Now);
    }

    /// <summary>The default folder of the log files: <c>%LOCALAPPDATA%\HyperVmware\Logs</c>.</summary>
    public static string DefaultFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperVmware", "Logs");

    /// <summary>True when this is a Debug build. A Debug build writes the log by default.</summary>
    public static bool IsDebugBuild =>
#if DEBUG
        true;
#else
        false;
#endif

    /// <summary>The folder of the log files.</summary>
    public string Folder { get; }

    /// <summary>
    /// Gives the path of the log file for a day.
    /// </summary>
    /// <param name="time">A time on the day.</param>
    /// <returns>The full path of the file.</returns>
    public string FileFor(DateTimeOffset time) => Path.Combine(Folder, $"{FilePrefix}{time:yyyy-MM-dd}{FileExtension}");

    /// <summary>
    /// Adds an entry for an error to the file of the current day, and then deletes the oldest files
    /// when there are more than <see cref="KeepFiles"/> files. More than one thread can call this method at the same time.
    /// </summary>
    /// <param name="error">The error.</param>
    /// <param name="source">The part of the application that caught the error, for example "UI thread".</param>
    /// <returns>The path of the file, or null when the file could not be written.</returns>
    public string? Write(Exception error, string source)
    {
        DateTimeOffset now = _clock();
        string path = FileFor(now);
        string entry = Format(error, source, now, _version);
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.AppendAllText(path, entry, Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }

            Prune();
        }

        return path;
    }

    /// <summary>
    /// Gives the text of one log entry: a header line with the time, the source, the version and the operating system,
    /// then the full error text. The error text has the type, the message and the stack trace of the error and of each inner error.
    /// </summary>
    /// <param name="error">The error.</param>
    /// <param name="source">The part of the application that caught the error.</param>
    /// <param name="time">The time of the error.</param>
    /// <param name="version">The application version.</param>
    /// <returns>The entry, with an empty line at the end.</returns>
    public static string Format(Exception error, string source, DateTimeOffset time, string version)
    {
        var text = new StringBuilder();
        text.Append("==== ").Append(time.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", System.Globalization.CultureInfo.InvariantCulture))
            .Append(" | ").Append(source)
            .Append(" | Hyper-VMware ").Append(version)
            .Append(" | ").Append(Environment.OSVersion.VersionString)
            .Append(" | .NET ").Append(Environment.Version)
            .AppendLine(" ====");
        text.AppendLine(error.ToString());
        text.AppendLine();
        return text.ToString();
    }

    /// <summary>
    /// Gives the text of the message that tells the user about an unexpected error.
    /// </summary>
    /// <param name="error">The error.</param>
    /// <param name="logPath">The log file that has the error, or null when the error is not in a log.</param>
    /// <returns>The text.</returns>
    public static string UserMessage(Exception error, string? logPath)
    {
        string where = logPath is null
            ? "To write the details of errors to a log file, select Edit > Preferences > Write unexpected errors to a log file."
            : $"The details are in this log file:\n{logPath}";
        return "An unexpected error occurred. The application continues to run, but the last operation possibly did not complete.\n\n"
            + $"{error.GetType().Name}: {error.Message}\n\n{where}";
    }

    /// <summary>
    /// Deletes the oldest log files, so that the folder keeps only <see cref="KeepFiles"/> files.
    /// The file names contain the date, so the name order is also the date order. A file that cannot be deleted stays.
    /// </summary>
    private void Prune()
    {
        try
        {
            string[] files = Directory.GetFiles(Folder, FilePrefix + "*" + FileExtension);
            if (files.Length <= KeepFiles)
            {
                return;
            }

            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string old in files.AsSpan(0, files.Length - KeepFiles))
            {
                try
                {
                    File.Delete(old);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
