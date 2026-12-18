using HyperVmware.Preferences;

namespace HyperVmware.Preferences.Tests;

/// <summary>
/// Tests for <see cref="PreferencesStore"/> and <see cref="AppPreferences"/>.
/// </summary>
public sealed class PreferencesStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "hvm-prefs-" + Guid.NewGuid().ToString("N"));

    /// <summary>Deletes the temporary folder.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>A missing file gives the defaults: tray icon always, background on, Ctrl+Alt, update checks on.</summary>
    [Fact]
    public void MissingFileGivesDefaults()
    {
        AppPreferences preferences = new PreferencesStore(Path.Combine(_folder, "none.json")).Load();

        Assert.Equal(new AppPreferences(), preferences);
        Assert.Equal(TrayIconMode.Always, preferences.TrayIcon);
        Assert.True(preferences.KeepRunningInBackground);
        Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Alt, preferences.HotkeyModifiers);
        Assert.True(preferences.CheckForUpdates);
        Assert.Null(preferences.UpdateChannel);
    }

    /// <summary>Save and Load give the same values, and the folder is made when it is not there.</summary>
    [Fact]
    public void SaveThenLoadRoundTrips()
    {
        var store = new PreferencesStore(Path.Combine(_folder, "sub", "preferences.json"));
        var saved = new AppPreferences
        {
            DefaultVmFolder = @"D:\VMs",
            TrayIcon = TrayIconMode.WhenVmsRunning,
            KeepRunningInBackground = false,
            NotifyStateChanges = false,
            HotkeyModifiers = HotkeyModifiers.Control | HotkeyModifiers.Shift,
            CheckForUpdates = false,
            UpdateChannel = UpdateChannel.Nightly,
            SkippedVersion = "1.2.0",
            LastUpdateCheck = new DateTimeOffset(2026, 12, 17, 6, 0, 0, TimeSpan.Zero),
        };

        Assert.True(store.Save(saved));
        Assert.Equal(saved, store.Load());
        Assert.False(File.Exists(store.FilePath + ".tmp"));
    }

    /// <summary>The file keeps enum values as text, so that a person can read and edit it.</summary>
    [Fact]
    public void FileUsesEnumNames()
    {
        var store = new PreferencesStore(Path.Combine(_folder, "preferences.json"));
        store.Save(new AppPreferences { TrayIcon = TrayIconMode.Never, UpdateChannel = UpdateChannel.Stable });

        string json = File.ReadAllText(store.FilePath);
        Assert.Contains("\"trayIcon\": \"never\"", json);
        Assert.Contains("\"updateChannel\": \"stable\"", json);
        Assert.Contains("\"hotkeyModifiers\": \"alt, control\"", json);
    }

    /// <summary>A damaged file gives the defaults.</summary>
    [Theory]
    [InlineData("{ not json")]
    [InlineData("[1, 2]")]
    [InlineData("{\"trayIcon\": \"sometimes\"}")]
    public void DamagedFileGivesDefaults(string content)
    {
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, "preferences.json");
        File.WriteAllText(path, content);

        Assert.Equal(new AppPreferences(), new PreferencesStore(path).Load());
    }

    /// <summary>Normalize removes bad values that a person can type in the file.</summary>
    [Fact]
    public void NormalizeCleansBadValues()
    {
        var bad = new AppPreferences
        {
            DefaultVmFolder = "   ",
            TrayIcon = (TrayIconMode)42,
            HotkeyModifiers = HotkeyModifiers.Alt,
            UpdateChannel = (UpdateChannel)9,
            SkippedVersion = " 1.0.0 ",
        };

        AppPreferences clean = bad.Normalize();

        Assert.Null(clean.DefaultVmFolder);
        Assert.Equal(TrayIconMode.Always, clean.TrayIcon);
        Assert.Equal(AppPreferences.DefaultHotkeyModifiers, clean.HotkeyModifiers);
        Assert.Null(clean.UpdateChannel);
        Assert.Equal("1.0.0", clean.SkippedVersion);
    }

    /// <summary>Without a channel, a nightly build uses the nightly channel and other builds use the stable channel.</summary>
    [Fact]
    public void EffectiveChannelFollowsRunningBuild()
    {
        var automatic = new AppPreferences();
        Assert.Equal(UpdateChannel.Nightly, automatic.EffectiveChannel(runningIsNightly: true));
        Assert.Equal(UpdateChannel.Stable, automatic.EffectiveChannel(runningIsNightly: false));

        var stable = new AppPreferences { UpdateChannel = UpdateChannel.Stable };
        Assert.Equal(UpdateChannel.Stable, stable.EffectiveChannel(runningIsNightly: true));
    }
}
