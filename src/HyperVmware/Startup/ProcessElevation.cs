using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;

namespace HyperVmware.Startup;

/// <summary>
/// The result of a request to start the application again as administrator.
/// </summary>
public enum ElevationResult
{
    /// <summary>The elevated process started. This process must close.</summary>
    Started,

    /// <summary>The user did not agree to the administrator prompt. This process continues without administrator rights.</summary>
    Declined,

    /// <summary>The elevated process did not start for another reason. This process continues without administrator rights.</summary>
    Failed,
}

/// <summary>
/// Finds the administrator rights of this process, and starts the application again as administrator.
/// </summary>
public static class ProcessElevation
{
    /// <summary>The Windows error when the user cancels the administrator prompt.</summary>
    private const int ErrorCancelled = 1223;

    /// <summary>
    /// Gives true when this process runs as administrator.
    /// </summary>
    public static bool IsElevated
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    /// <summary>
    /// Starts this program again as administrator, with the same working folder. Windows shows the administrator prompt.
    /// </summary>
    /// <param name="arguments">The command line arguments for the new process.</param>
    /// <returns>The result. See <see cref="ElevationResult"/>.</returns>
    public static ElevationResult RelaunchElevated(IEnumerable<string> arguments)
    {
        string? path = Environment.ProcessPath;
        if (string.IsNullOrEmpty(path))
        {
            return ElevationResult.Failed;
        }

        var start = new ProcessStartInfo(path)
        {
            UseShellExecute = true,
            Verb = "runas",
            // An elevated process starts in the system folder when the working folder is not set.
            WorkingDirectory = Environment.CurrentDirectory,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using Process? process = Process.Start(start);
            return process is null ? ElevationResult.Failed : ElevationResult.Started;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return ElevationResult.Declined;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return ElevationResult.Failed;
        }
    }
}
