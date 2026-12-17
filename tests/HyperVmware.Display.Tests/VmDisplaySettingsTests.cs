using HyperVmware.Displays;
using HyperVmware.Services;
using Xunit;

namespace HyperVmware.Display.Tests;

/// <summary>
/// Tests for <see cref="VmDisplaySettings"/>, <see cref="VmDisplaySettingsStore"/> and <see cref="VmFilePath"/>.
/// </summary>
public sealed class VmDisplaySettingsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hvm-display-tests-" + Guid.NewGuid().ToString("N"));

    /// <summary>
    /// Deletes the temporary folder of the test.
    /// </summary>
    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    /// <summary>
    /// Makes sure that the recent list puts the newest program first, removes duplicates and has a limit.
    /// </summary>
    [Fact]
    public void WithRecent_NewestFirstNoDuplicatesLimited()
    {
        var settings = new VmDisplaySettings();
        for (int i = 0; i < VmDisplaySettings.MaxRecentPrograms + 3; i++)
        {
            settings = settings.WithRecent(new SeamlessProgram($"p{i}", $"C:\\p{i}.exe"));
        }

        Assert.Equal(VmDisplaySettings.MaxRecentPrograms, settings.RecentPrograms.Count);
        Assert.Equal("p10", settings.RecentPrograms[0].DisplayName);

        settings = settings.WithRecent(new SeamlessProgram("again", "c:\\P5.EXE"));
        Assert.Equal("again", settings.RecentPrograms[0].DisplayName);
        Assert.Single(settings.RecentPrograms, p => p.ExecutablePath.Equals("C:\\p5.exe", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(VmDisplaySettings.MaxRecentPrograms, settings.RecentPrograms.Count);
    }

    /// <summary>
    /// Makes sure that a built-in program does not go into the recent list.
    /// </summary>
    [Fact]
    public void WithRecent_IgnoresBuiltInPrograms()
    {
        var settings = new VmDisplaySettings();

        Assert.Same(settings, settings.WithRecent(SeamlessProgram.Shell));
    }

    /// <summary>
    /// Makes sure that the store writes and reads the settings, and that a bad layout text gives no layout.
    /// </summary>
    [Fact]
    public void Store_RoundTrips()
    {
        var store = new VmDisplaySettingsStore(_root);
        var settings = new VmDisplaySettings { MonitorLayout = "1,0" }
            .WithRecent(new SeamlessProgram("app", "C:\\app.exe", "-x", "C:\\"));

        Assert.True(store.Save("HV01", "abc-def", settings));
        VmDisplaySettings read = store.Load("hv01", "ABC-DEF");

        Assert.Equal("1,0", read.MonitorLayout);
        Assert.Equal("1,0", read.GetLayout()!.ToSelectedMonitorsText());
        Assert.Equal(settings.RecentPrograms, read.RecentPrograms);
        Assert.Null((read with { MonitorLayout = "x" }).GetLayout());
    }

    /// <summary>
    /// Makes sure that a missing or damaged file gives the default settings.
    /// </summary>
    [Fact]
    public void Store_MissingOrDamagedFileGivesDefault()
    {
        var store = new VmDisplaySettingsStore(_root);
        Assert.Null(store.Load("h", "missing").MonitorLayout);

        string path = VmFilePath.For(_root, "h", "bad", ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{ not json");

        VmDisplaySettings read = store.Load("h", "bad");
        Assert.Null(read.MonitorLayout);
        Assert.Empty(read.RecentPrograms);
    }

    /// <summary>
    /// Makes sure that the file path uses lowercase hosts, uppercase IDs and no characters that are not permitted.
    /// </summary>
    [Fact]
    public void VmFilePath_IsSafeAndNormalized()
    {
        string path = VmFilePath.For("root", "HV01", "abc", ".json");
        Assert.Equal(Path.Combine("root", "hv01", "ABC.json"), path);

        string unsafePath = VmFilePath.For("root", "a/b", "c\0d", ".png");
        Assert.Equal(Path.Combine("root", "a_b", "C_D.png"), unsafePath);
    }
}
