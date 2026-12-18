using System.IO;
using System.Runtime.ExceptionServices;
using HyperVmware.Consoles;
using HyperVmware.Preferences;
using HyperVmware.Services;
using HyperVmware.ViewModels.Preferences;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the unexpected error handling: the <see cref="ErrorLog"/>, the error log preference,
/// and the live console that crashed the application when the user selected a running virtual machine.
/// </summary>
public sealed class ErrorHandlingTests : IDisposable
{
    private static readonly DateTimeOffset Day = new(2026, 12, 18, 9, 30, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "hvm-errors-" + Guid.NewGuid().ToString("N"));

    /// <summary>
    /// Deletes the temporary folder.
    /// </summary>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>
    /// An entry has the time, the source, the version, the error type, the message, the inner error and the stack trace.
    /// Two errors on the same day go into the same file.
    /// </summary>
    [Fact]
    public void LogEntryHasStackTrace()
    {
        var log = new ErrorLog(_folder, "1.2.3-test", () => Day);
        Exception error = Thrown(new InvalidOperationException("Outer problem", new ArgumentException("Inner problem")));

        string? path = log.Write(error, "UI thread");
        log.Write(Thrown(new NotSupportedException("Second problem")), "Windows Forms UI thread");

        Assert.Equal(Path.Combine(_folder, "errors-2026-12-18.log"), path);
        string text = File.ReadAllText(path!);
        Assert.Contains("2026-12-18 09:30:00.000 +00:00 | UI thread | Hyper-VMware 1.2.3-test", text);
        Assert.Contains("System.InvalidOperationException: Outer problem", text);
        Assert.Contains("System.ArgumentException: Inner problem", text);
        Assert.Contains(nameof(Thrown), text);
        Assert.Contains("System.NotSupportedException: Second problem", text);
        Assert.Single(Directory.GetFiles(_folder));
    }

    /// <summary>The log keeps only the newest files and deletes the oldest files.</summary>
    [Fact]
    public void LogKeepsNewestFiles()
    {
        DateTimeOffset now = Day;
        var log = new ErrorLog(_folder, "1.0.0", () => now);
        for (int day = 0; day < ErrorLog.KeepFiles + 3; day++)
        {
            now = Day.AddDays(day);
            log.Write(new InvalidOperationException("Problem"), "UI thread");
        }

        string[] names = Directory.GetFiles(_folder).Select(p => Path.GetFileName(p)).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(ErrorLog.KeepFiles, names.Length);
        Assert.Equal("errors-2026-12-21.log", names[0]);
        Assert.Equal("errors-2026-12-30.log", names[^1]);
    }

    /// <summary>The message names the error and the log file, or tells the user how to turn on the log.</summary>
    [Fact]
    public void UserMessageNamesLogFile()
    {
        var error = new NotSupportedException("Event DragEnter is not valid on this ActiveX control.");

        Assert.Contains(@"C:\Logs\errors-2026-12-18.log", ErrorLog.UserMessage(error, @"C:\Logs\errors-2026-12-18.log"));
        Assert.Contains("NotSupportedException: Event DragEnter", ErrorLog.UserMessage(error, null));
        Assert.Contains("Edit > Preferences", ErrorLog.UserMessage(error, null));
    }

    /// <summary>
    /// Without a value in the preferences file, the error log follows the build: on for Debug builds, off for other builds.
    /// A value in the file wins.
    /// </summary>
    [Fact]
    public void ErrorLogDefaultFollowsBuild()
    {
        Assert.True(new AppPreferences().EffectiveWriteErrorLog(isDebugBuild: true));
        Assert.False(new AppPreferences().EffectiveWriteErrorLog(isDebugBuild: false));
        Assert.False(new AppPreferences { WriteErrorLog = false }.EffectiveWriteErrorLog(isDebugBuild: true));
        Assert.True(new AppPreferences { WriteErrorLog = true }.EffectiveWriteErrorLog(isDebugBuild: false));

        var controller = new PreferencesController(null, null, new NoLauncher());
        Assert.Equal(ErrorLog.IsDebugBuild, controller.WritesErrorLog);
    }

    /// <summary>
    /// The dialog keeps "follow the build" when the user does not change the check box, and keeps the value when the user changes it.
    /// </summary>
    [Fact]
    public void DialogKeepsAutomaticErrorLog()
    {
        var controller = new PreferencesController(null, null, new NoLauncher());
        var dialog = new PreferencesViewModel(controller);

        Assert.Equal(controller.WritesErrorLog, dialog.WriteErrorLog);
        Assert.Null(dialog.ToPreferences().WriteErrorLog);

        dialog.WriteErrorLog = !controller.WritesErrorLog;
        Assert.Equal(!controller.WritesErrorLog, dialog.ToPreferences().WriteErrorLog);
    }

    /// <summary>
    /// Regression test: the live console of a running virtual machine is made without an error.
    /// Before the fix, the constructor added a DragEnter handler to the ActiveX host, and AxHost threw NotSupportedException.
    /// The constructor does not make the ActiveX control, so the test does not need the Remote Desktop client.
    /// </summary>
    [Fact]
    public void LiveConsoleIsMadeWithoutError()
    {
        Exception? failure = RunOnSta(() =>
        {
            using var console = new RdpVmConsole(HostConnection.Local, Guid.NewGuid().ToString(), "Test VM");
            Assert.NotNull(console.View);
        });

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    /// <summary>
    /// Throws an error and catches it, so that the error has a stack trace.
    /// </summary>
    /// <param name="error">The error to throw.</param>
    /// <returns>The caught error.</returns>
    private static Exception Thrown(Exception error)
    {
        try
        {
            throw error;
        }
        catch (Exception caught)
        {
            return caught;
        }
    }

    /// <summary>
    /// Runs an action on a new single-threaded apartment (STA) thread, as WPF and ActiveX controls need.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <returns>The error of the action, or null.</returns>
    private static Exception? RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return failure;
    }

    /// <summary>A launcher that opens nothing.</summary>
    private sealed class NoLauncher : IUrlLauncher
    {
        /// <inheritdoc />
        public void Open(string target)
        {
        }
    }
}
