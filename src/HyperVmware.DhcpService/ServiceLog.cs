using System.Globalization;

namespace HyperVmware.DhcpService;

/// <summary>
/// A small text log in the folder of the service. When the file is larger than 1 MB, the log moves it to
/// "service.log.1" and starts a new file, so that the log does not fill the disk.
/// </summary>
internal sealed class ServiceLog
{
    /// <summary>The file name of the log.</summary>
    public const string FileName = "service.log";

    private const long MaxLength = 1024 * 1024;
    private readonly object _gate = new();
    private readonly string? _path;

    /// <summary>
    /// Makes a log.
    /// </summary>
    /// <param name="folder">The folder of the log file, or null to write only to the console.</param>
    public ServiceLog(string? folder)
    {
        _path = folder is null ? null : Path.Combine(folder, FileName);
    }

    /// <summary>
    /// Writes one line with the time. A log that cannot write does not stop the service.
    /// </summary>
    /// <param name="message">The text.</param>
    public void Write(string message)
    {
        string line = $"{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}  {message}";
        Console.WriteLine(line);
        if (_path is null)
        {
            return;
        }

        lock (_gate)
        {
            try
            {
                var info = new FileInfo(_path);
                if (info.Exists && info.Length > MaxLength)
                {
                    File.Move(_path, _path + ".1", overwrite: true);
                }

                File.AppendAllText(_path, line + Environment.NewLine);
            }
            catch (IOException)
            {
                // The log is not necessary for the service. Ignore a full or locked disk.
            }
            catch (UnauthorizedAccessException)
            {
                // Same as above.
            }
        }
    }
}
