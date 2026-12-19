using System.Text;
using HyperVmware.Displays;
using Xunit;

namespace HyperVmware.Display.Tests;

/// <summary>
/// Tests for the console session settings: <see cref="ConsoleResources"/>, <see cref="SessionResolution"/> and the
/// session values of <see cref="VmDisplaySettings"/>.
/// </summary>
public sealed class ConsoleSessionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hvm-session-tests-" + Guid.NewGuid().ToString("N"));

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
    /// The default resources are the defaults of Virtual Machine Connection: clipboard, printers and smart cards,
    /// sound on this computer, no drives and no microphone.
    /// </summary>
    [Fact]
    public void DefaultResourcesMatchVmConnect()
    {
        ConsoleResources d = ConsoleResources.Default;
        Assert.True(d.Clipboard && d.Printers && d.SmartCards);
        Assert.False(d.Drives || d.AudioRecording);
        Assert.Equal(AudioPlayback.ThisComputer, d.Audio);
        Assert.Equal(WindowsKeyTarget.FullScreenOnly, d.WindowsKeys);
    }

    /// <summary>
    /// The .rdp settings use the names and values of the Remote Desktop client.
    /// </summary>
    [Fact]
    public void RdpSettingsUseClientNames()
    {
        var text = new StringBuilder();
        new ConsoleResources(Clipboard: false, Drives: true, Audio: AudioPlayback.DoNotPlay, AudioRecording: true, WindowsKeys: WindowsKeyTarget.VirtualMachine)
            .AppendRdpSettings(text);
        string[] lines = text.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(
            new[]
            {
                "redirectclipboard:i:0",
                "redirectprinters:i:1",
                "redirectsmartcards:i:1",
                "drivestoredirect:s:*",
                "audiomode:i:2",
                "audiocapturemode:i:1",
                "keyboardhook:i:1",
            },
            lines);
    }

    /// <summary>
    /// A fitted resolution stays inside the protocol limits and has an even width. A small area gives no resolution.
    /// </summary>
    /// <param name="width">The area width.</param>
    /// <param name="height">The area height.</param>
    /// <param name="expected">The expected resolution text, or null.</param>
    [Theory]
    [InlineData(1280, 720, "1280x720")]
    [InlineData(1281.7, 719.4, "1280x719")]
    [InlineData(9000, 9000, "8192x8192")]
    [InlineData(199, 600, null)]
    [InlineData(600, 100, null)]
    [InlineData(double.NaN, 600, null)]
    public void FitStaysInsideTheLimits(double width, double height, string? expected)
    {
        Assert.Equal(expected, SessionResolution.Fit(width, height)?.ToString());
    }

    /// <summary>
    /// Only "WIDTHxHEIGHT" text inside the limits, with an even width, is a resolution.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="valid">True when the text is a resolution.</param>
    [Theory]
    [InlineData("1920x1080", true)]
    [InlineData(" 2560X1440 ", true)]
    [InlineData("1921x1080", false)]
    [InlineData("100x100", false)]
    [InlineData("1920", false)]
    [InlineData("x1080", false)]
    [InlineData("-1920x1080", false)]
    [InlineData(null, false)]
    public void TryParseChecksTheText(string? text, bool valid)
    {
        Assert.Equal(valid, SessionResolution.TryParse(text, out SessionResolution resolution));
        if (valid)
        {
            Assert.Equal(text!.Trim().ToLowerInvariant(), resolution.ToString());
        }
    }

    /// <summary>
    /// Each preset is a correct resolution, and its text reads back to the same value.
    /// </summary>
    [Fact]
    public void PresetsRoundTrip()
    {
        foreach (SessionResolution preset in SessionResolution.Presets)
        {
            Assert.True(SessionResolution.TryParse(preset.ToString(), out SessionResolution read));
            Assert.Equal(preset, read);
        }
    }

    /// <summary>
    /// Settings without session values give a basic session, the default resources, no fixed resolution and Autofit Guest on.
    /// </summary>
    [Fact]
    public void NewSettingsUseTheDefaults()
    {
        var settings = new VmDisplaySettings();
        Assert.False(settings.EnhancedSession);
        Assert.Same(ConsoleResources.Default, settings.GetResources());
        Assert.Null(settings.GetResolution());
        Assert.True(settings.AutofitGuest);
        Assert.Null((settings with { Resolution = "bad" }).GetResolution());
    }

    /// <summary>
    /// The store keeps the session values. A file from an older version, without them, gives Autofit Guest on.
    /// </summary>
    [Fact]
    public void StoreKeepsSessionValues()
    {
        var store = new VmDisplaySettingsStore(_root);
        var settings = new VmDisplaySettings
        {
            EnhancedSession = true,
            Resources = new ConsoleResources(Drives: true, Audio: AudioPlayback.RemoteComputer),
            Resolution = "1600x900",
            AutofitGuest = false,
            HostMouseInput = true,
        };

        Assert.True(store.Save("hv", "vm1", settings));
        VmDisplaySettings read = store.Load("hv", "vm1");
        Assert.True(read.EnhancedSession);
        Assert.Equal(settings.Resources, read.Resources);
        Assert.Equal(new SessionResolution(1600, 900), read.GetResolution());
        Assert.False(read.AutofitGuest);
        Assert.True(read.HostMouseInput);

        string old = Services.VmFilePath.For(_root, "hv", "vm2", ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(old)!);
        File.WriteAllText(old, "{ \"monitorLayout\": \"0\" }");
        VmDisplaySettings legacy = store.Load("hv", "vm2");
        Assert.True(legacy.AutofitGuest);
        Assert.False(legacy.EnhancedSession);
        Assert.Null(legacy.Resources);
        Assert.False(legacy.HostMouseInput);
    }
}
