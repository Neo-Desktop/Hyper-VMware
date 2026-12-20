using System.Windows;
using HyperVmware.Services;
using HyperVmware.Startup;

namespace HyperVmware;

/// <summary>
/// The entry point of the application. It does the checks that can close the process before WPF starts,
/// shows the splash screen, and then runs <see cref="App"/>.
/// </summary>
/// <remarks>
/// The checks for a running instance and for administrator rights come before the application object is made.
/// Thus a process that only starts the elevated process, or only shows the window of the running instance,
/// does not load the WPF resources of the application. This makes these starts faster.
/// </remarks>
public static class Program
{
    /// <summary>The name part of the named event that finds a running instance in the same Windows session.</summary>
    internal const string InstanceName = "HyperVmware-5A3C9E61";

    /// <summary>The splash screen image. It is a WPF resource of this assembly.</summary>
    private const string SplashResource = "Assets/Splash.png";

    /// <summary>
    /// Starts the application. The steps are:
    /// <list type="number">
    /// <item>The internal shared folder helper runs without checks and without a splash screen.</item>
    /// <item>Outside demo mode, the single instance and administrator checks run. They can close this process.</item>
    /// <item>The splash screen shows. Windows draws it, so it shows before WPF loads the main window.</item>
    /// <item>The application runs. It closes the splash screen when the main window shows.</item>
    /// </list>
    /// </summary>
    /// <param name="args">The command line arguments.</param>
    /// <returns>The exit code of the process.</returns>
    [STAThread]
    public static int Main(string[] args)
    {
        var timeline = new StartupTimeline();
        bool helper = StartupOptions.ReadOption(args, ShareProvisionRequest.CommandLineOption) is not null;
        var options = new StartupOptions(args);
        SessionInstance? instance = null;

        if (!helper && !options.Demo && !StartSingleElevatedInstance(options, out instance))
        {
            return 0;
        }

        timeline.Mark("Instance and administrator checks");

        SplashScreen? splash = null;
        if (!helper && !options.NoSplash)
        {
            splash = new SplashScreen(typeof(Program).Assembly, SplashResource);
            splash.Show(autoClose: false);
            timeline.Mark("Splash screen shown");
        }

        var app = new App(instance, splash, timeline);
        app.InitializeComponent();
        timeline.Mark("Application resources loaded");
        return app.Run();
    }

    /// <summary>
    /// Makes sure that only one instance runs in the Windows session, and that it runs as administrator.
    /// </summary>
    /// <param name="options">The command line options.</param>
    /// <param name="instance">The instance object of this process when it continues; otherwise null.</param>
    /// <returns>True when this process must continue. False when this process must close.</returns>
    /// <remarks>
    /// The steps are:
    /// <list type="number">
    /// <item>When an instance runs, tell it to show its window, and close. The first instance can be hidden in the notification area.
    /// This step comes first, so that a second start does not show the administrator prompt.</item>
    /// <item>When this process is not elevated and <c>--no-elevate</c> is not given, start the application again as administrator, and close.
    /// When the user does not agree to the administrator prompt, continue without administrator rights.</item>
    /// <item>Claim the instance of the Windows session. When another instance started in the meantime, tell it to show its window, and close.</item>
    /// </list>
    /// </remarks>
    private static bool StartSingleElevatedInstance(StartupOptions options, out SessionInstance? instance)
    {
        instance = null;
        if (SessionInstance.SignalExisting(InstanceName))
        {
            return false;
        }

        if (options.ShouldRequestElevation(ProcessElevation.IsElevated)
            && ProcessElevation.RelaunchElevated(options.ElevatedArguments()) == ElevationResult.Started)
        {
            return false;
        }

        return SessionInstance.TryClaim(InstanceName, out instance);
    }
}
