using System.IO;
using HyperVmware.Preferences;
using HyperVmware.Services.Updates;
using HyperVmware.ViewModels.Preferences;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for <see cref="PreferencesController"/>, <see cref="PreferencesViewModel"/> and <see cref="UpdateCheckViewModel"/>.
/// The update service uses a fake release source, so that the tests do not use the network.
/// </summary>
public sealed class PreferencesTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "hvm-prefs-ui-" + Guid.NewGuid().ToString("N"));

    /// <summary>A release source that gives a fixed list and counts the calls.</summary>
    private sealed class FakeSource : IReleaseSource
    {
        /// <summary>The releases to give.</summary>
        public List<ReleaseInfo> Releases { get; } = new();

        /// <summary>The number of calls.</summary>
        public int Calls { get; private set; }

        /// <inheritdoc />
        public Task<IReadOnlyList<ReleaseInfo>> GetReleasesAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<IReadOnlyList<ReleaseInfo>>(Releases);
        }
    }

    /// <summary>A launcher that keeps the opened targets.</summary>
    private sealed class FakeLauncher : IUrlLauncher
    {
        /// <summary>The opened targets.</summary>
        public List<string> Opened { get; } = new();

        /// <inheritdoc />
        public void Open(string target) => Opened.Add(target);
    }

    /// <summary>Deletes the temporary folder.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>
    /// Makes a controller with a file store, the fake source and running version 1.0.0.
    /// </summary>
    /// <param name="source">The fake source.</param>
    /// <param name="launcher">The fake launcher.</param>
    /// <returns>The controller.</returns>
    private PreferencesController Controller(FakeSource source, FakeLauncher? launcher = null)
    {
        AppVersion.TryParse("1.0.0", out AppVersion? version);
        var updates = new UpdateService(source, version!, () => Now, "x64");
        return new PreferencesController(new PreferencesStore(Path.Combine(_folder, "preferences.json")), updates, launcher ?? new FakeLauncher());
    }

    /// <summary>
    /// Makes a stable release.
    /// </summary>
    /// <param name="tag">The tag.</param>
    /// <returns>The release.</returns>
    private static ReleaseInfo Release(string tag) =>
        new(tag, tag, false, false, Now.AddDays(-1), $"https://example.test/{tag}", null,
            new[] { new ReleaseAsset($"HyperVmware-{tag}-win-x64.zip", $"https://example.test/{tag}.zip") });

    /// <summary>Update saves the file and raises Changed one time. Equal preferences do not raise it.</summary>
    [Fact]
    public void UpdateSavesAndNotifies()
    {
        PreferencesController controller = Controller(new FakeSource());
        int changes = 0;
        controller.Changed += (_, _) => changes++;

        Assert.True(controller.Update(controller.Current with { TrayIcon = TrayIconMode.Never }));
        controller.Update(controller.Current);

        Assert.Equal(1, changes);
        Assert.Equal(TrayIconMode.Never, new PreferencesStore(controller.FilePath).Load().TrayIcon);
    }

    /// <summary>The dialog keeps "follow the running build" when the user does not change the channel.</summary>
    [Fact]
    public void DialogKeepsAutomaticChannel()
    {
        PreferencesController controller = Controller(new FakeSource());
        var dialog = new PreferencesViewModel(controller) { DefaultVmFolder = @"  D:\VMs  ", HotkeyModifiers = Hotkeys.Presets[1] };

        AppPreferences result = dialog.ToPreferences();

        Assert.Null(result.UpdateChannel);
        Assert.Equal(@"D:\VMs", result.DefaultVmFolder);
        Assert.Equal(Hotkeys.Presets[1], result.HotkeyModifiers);
        Assert.Equal("Ctrl+Shift+Alt+Enter", dialog.Shortcuts[0].Gesture);

        dialog.IsNightlyChannel = true;
        Assert.False(dialog.IsStableChannel);
        Assert.Equal(UpdateChannel.Nightly, dialog.ToPreferences().UpdateChannel);
    }

    /// <summary>With the icon mode "Never", the background check box is not available and the hint tells that close exits.</summary>
    [Fact]
    public void NeverIconDisablesBackground()
    {
        var dialog = new PreferencesViewModel(Controller(new FakeSource())) { TrayIcon = TrayIconMode.Never };

        Assert.False(dialog.CanKeepRunning);
        Assert.Contains("closes the application", dialog.BackgroundHint);
    }

    /// <summary>The automatic check runs one time each day, keeps the time and does not offer a skipped version.</summary>
    [Fact]
    public async Task AutomaticCheckRunsDailyAndHonorsSkip()
    {
        var source = new FakeSource { Releases = { Release("v1.1.0") } };
        PreferencesController controller = Controller(source);

        UpdateOffer? offer = await controller.RunAutomaticCheckAsync(Now);
        Assert.Equal("1.1.0", offer?.VersionText);
        Assert.Equal(Now, controller.Current.LastUpdateCheck);

        Assert.Null(await controller.RunAutomaticCheckAsync(Now.AddHours(2)));
        Assert.Equal(1, source.Calls);

        controller.SkipVersion("1.1.0");
        Assert.Null(await controller.RunAutomaticCheckAsync(Now.AddDays(2)));
        Assert.Equal(2, source.Calls);
    }

    /// <summary>The automatic check does nothing when the user turned it off.</summary>
    [Fact]
    public async Task AutomaticCheckCanBeOff()
    {
        var source = new FakeSource { Releases = { Release("v1.1.0") } };
        PreferencesController controller = Controller(source);
        controller.Update(controller.Current with { CheckForUpdates = false });

        Assert.Null(await controller.RunAutomaticCheckAsync(Now));
        Assert.Equal(0, source.Calls);
    }

    /// <summary>A manual check shows the offer, opens the download and skips the version on request.</summary>
    [Fact]
    public async Task ManualCheckOffersDownloadAndSkip()
    {
        var launcher = new FakeLauncher();
        PreferencesController controller = Controller(new FakeSource { Releases = { Release("v2.0.0") } }, launcher);
        var check = new UpdateCheckViewModel(controller);
        bool skipped = false;
        check.Skipped += (_, _) => skipped = true;

        await check.CheckAsync();
        Assert.True(check.HasOffer);
        Assert.Equal("Version 2.0.0 is available.", check.StatusText);
        Assert.Equal("v2.0.0", check.OfferTitle.Split(' ')[0]);

        check.DownloadCommand.Execute(null);
        check.SkipCommand.Execute(null);

        Assert.Equal("https://example.test/v2.0.0.zip", Assert.Single(launcher.Opened));
        Assert.True(skipped);
        Assert.Equal("2.0.0", controller.Current.SkippedVersion);
    }

    /// <summary>Without an update service (demo mode), the check is not available.</summary>
    [Fact]
    public void NoServiceMeansNoCheck()
    {
        var controller = new PreferencesController(null, null, new FakeLauncher());
        var check = new UpdateCheckViewModel(controller);

        Assert.False(check.CanCheck);
        Assert.Contains("demo mode", check.StatusText);
    }
}
