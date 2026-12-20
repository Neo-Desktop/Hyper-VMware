using HyperVmware.Startup;

namespace HyperVmware.Preferences.Tests;

/// <summary>
/// Tests for <see cref="StartupOptions"/>: the command line options and the rule for the administrator prompt.
/// </summary>
public sealed class StartupOptionsTests
{
    /// <summary>
    /// Without options, a process that is not elevated asks for administrator rights.
    /// </summary>
    [Fact]
    public void NoOptions_NotElevated_RequestsElevation()
    {
        var options = new StartupOptions([]);

        Assert.True(options.ShouldRequestElevation(isElevated: false));
    }

    /// <summary>
    /// An elevated process does not ask again.
    /// </summary>
    [Fact]
    public void Elevated_DoesNotRequestElevation()
    {
        var options = new StartupOptions([]);

        Assert.False(options.ShouldRequestElevation(isElevated: true));
    }

    /// <summary>
    /// The options that stop the administrator prompt. The names are not case-sensitive.
    /// </summary>
    /// <param name="option">The option.</param>
    [Theory]
    [InlineData("--no-elevate")]
    [InlineData("--NO-ELEVATE")]
    [InlineData("--demo")]
    [InlineData("--elevation-requested")]
    public void Option_StopsElevation(string option)
    {
        var options = new StartupOptions(["--host", "hv01", option]);

        Assert.False(options.ShouldRequestElevation(isElevated: false));
    }

    /// <summary>
    /// The elevated process gets all arguments in the same order, then the internal marker.
    /// </summary>
    [Fact]
    public void ElevatedArguments_KeepArgumentsAndAddMarker()
    {
        var options = new StartupOptions(["--host", "hv 01"]);

        Assert.Equal(new[] { "--host", "hv 01", StartupOptions.ElevationRequestedOption }, options.ElevatedArguments());
    }

    /// <summary>
    /// The marker is not added two times.
    /// </summary>
    [Fact]
    public void ElevatedArguments_MarkerOnlyOnce()
    {
        var options = new StartupOptions([StartupOptions.ElevationRequestedOption]);

        Assert.Equal(new[] { StartupOptions.ElevationRequestedOption }, options.ElevatedArguments());
    }

    /// <summary>
    /// The host option reads the next argument, and an option without a value gives null.
    /// </summary>
    [Fact]
    public void Host_ReadsValue()
    {
        Assert.Equal("hv01", new StartupOptions(["--no-elevate", "--HOST", "hv01"]).Host);
        Assert.Null(new StartupOptions(["--host"]).Host);
        Assert.Null(new StartupOptions([]).Host);
    }

    /// <summary>
    /// Without options, the splash screen shows and the startup trace is off.
    /// </summary>
    [Fact]
    public void NoOptions_SplashOn_TraceOff()
    {
        var options = new StartupOptions([]);

        Assert.False(options.NoSplash);
        Assert.False(options.StartupTrace);
    }

    /// <summary>
    /// --no-splash and --startup-trace are read. The names are not case-sensitive.
    /// </summary>
    [Fact]
    public void SplashAndTraceOptions_AreRead()
    {
        var options = new StartupOptions(["--NO-SPLASH", "--startup-trace"]);

        Assert.True(options.NoSplash);
        Assert.True(options.StartupTrace);
        Assert.True(options.ShouldRequestElevation(isElevated: false));
    }
}
