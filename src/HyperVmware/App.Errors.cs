using System.Windows;
using System.Windows.Threading;
using HyperVmware.Services;
using HyperVmware.Services.Updates;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="App"/> that handles unexpected errors. The handler runs in all builds.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>An error on the UI thread (WPF or Windows Forms) shows a message, and the application continues to run.</item>
/// <item>An error on another thread stops the application. .NET does not let the application continue.</item>
/// <item>An error in a task that nothing waits for is ignored.</item>
/// </list>
/// When the preference "Write unexpected errors to a log file" is on, each error also goes into the <see cref="ErrorLog"/>,
/// with its stack trace. Debug builds write the log by default. The user can change this in Edit > Preferences.
/// </remarks>
public partial class App
{
    private static readonly Lazy<ErrorLog> Log = new(() =>
        new ErrorLog(ErrorLog.DefaultFolder, AppVersion.FromAssembly(typeof(App).Assembly).ToString()));

    private bool _showingError;

    /// <summary>
    /// Adds the handlers for unexpected errors. Call this method first in <see cref="OnStartup"/>,
    /// before the application makes a Windows Forms control.
    /// </summary>
    private void InstallErrorHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        // The Remote Desktop console is a Windows Forms control. Windows Forms catches the errors of its own
        // messages and sends them to this event, not to the WPF dispatcher.
        System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.CatchException);
        System.Windows.Forms.Application.ThreadException += (_, e) => ReportUiError(e.Exception, "Windows Forms UI thread");
    }

    /// <summary>
    /// Handles an error on the WPF UI thread. The application continues to run.
    /// </summary>
    /// <param name="sender">The dispatcher.</param>
    /// <param name="e">The error.</param>
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        ReportUiError(e.Exception, "UI thread");
    }

    /// <summary>
    /// Writes an error on another thread to the log. The application stops after this event.
    /// </summary>
    /// <param name="sender">The application domain.</param>
    /// <param name="e">The error.</param>
    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception error)
        {
            WriteToLog(error, e.IsTerminating ? "Background thread (the application stops)" : "Background thread");
        }
    }

    /// <summary>
    /// Writes the error of a task that nothing waits for to the log, and marks the error as seen.
    /// </summary>
    /// <param name="sender">The task.</param>
    /// <param name="e">The error.</param>
    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        WriteToLog(e.Exception, "Task that nothing waits for");
        e.SetObserved();
    }

    /// <summary>
    /// Writes an error on the UI thread to the log and shows a message. When an error occurs while the message shows,
    /// the error goes only into the log, so that the messages do not stack up.
    /// </summary>
    /// <param name="error">The error.</param>
    /// <param name="source">The part of the application that caught the error.</param>
    private void ReportUiError(Exception error, string source)
    {
        string? path = WriteToLog(error, source);
        if (_showingError)
        {
            return;
        }

        _showingError = true;
        try
        {
            // The message box must not be behind the splash screen.
            CloseSplash();
            string text = ErrorLog.UserMessage(error, path);
            Window? owner = MainWindow is { IsLoaded: true, IsVisible: true } window ? window : null;
            if (owner is null)
            {
                MessageBox.Show(text, "Hyper-VMware", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            else
            {
                MessageBox.Show(owner, text, "Hyper-VMware", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        finally
        {
            _showingError = false;
        }
    }

    /// <summary>
    /// Writes an error to the log when the log is on.
    /// </summary>
    /// <param name="error">The error.</param>
    /// <param name="source">The part of the application that caught the error.</param>
    /// <returns>The log file, or null when the log is off or the file could not be written.</returns>
    private static string? WriteToLog(Exception error, string source)
    {
        try
        {
            return Preferences.WritesErrorLog ? Log.Value.Write(error, source) : null;
        }
        catch (Exception)
        {
            // The handler must not throw a second error.
            return null;
        }
    }
}
