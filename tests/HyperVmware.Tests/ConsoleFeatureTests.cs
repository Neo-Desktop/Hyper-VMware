using HyperVmware.Consoles;
using HyperVmware.Displays;
using HyperVmware.Models;
using HyperVmware.Models.Settings;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the console features of the VM menu: Removable Devices, the console session settings dialog,
/// the session values of the display settings and the .rdp file.
/// </summary>
public sealed class ConsoleFeatureTests
{
    /// <summary>
    /// The menu text names the controller, the location and the file of a DVD drive, or "Empty".
    /// </summary>
    [Fact]
    public void DvdTextNamesPlaceAndMedia()
    {
        VmHardwareSettings gen1 = TestData.Settings(TestData.Gen1Off);
        DriveSettings drive = Assert.Single(RemovableDevices.DvdDrives(gen1));
        Assert.Equal("CD/DVD (IDE 1:0): setup.iso", RemovableDevices.DriveText(gen1, drive));

        VmHardwareSettings ejected = RemovableDevices.WithDvdMedia(gen1, drive.Id, string.Empty);
        DriveSettings empty = Assert.Single(RemovableDevices.DvdDrives(ejected));
        Assert.Equal("CD/DVD (IDE 1:0): Empty", RemovableDevices.DriveText(ejected, empty));
    }

    /// <summary>
    /// Insert and eject change only the media of the DVD drive, and the settings service keeps the change while the virtual machine runs.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task InsertAndEjectWhileRunning()
    {
        DemoVmSettingsService service = TestData.Service();
        VmHardwareSettings original = await service.GetSettingsAsync(TestData.Gen2Running.Id);
        DriveSettings dvd = RemovableDevices.DvdDrives(original)[0];

        VmHardwareSettings inserted = RemovableDevices.WithDvdMedia(original, dvd.Id, @" D:\ISO\tools.iso ");
        Assert.Equal(original.Drives.Count, inserted.Drives.Count);
        Assert.Equal(@"D:\ISO\tools.iso", inserted.Drives.Single(d => d.Id == dvd.Id).MediaPath);
        Assert.All(original.Drives.Where(d => d.Id != dvd.Id), d => Assert.Contains(d, inserted.Drives));

        await service.ApplyAsync(original, inserted);
        VmHardwareSettings stored = await service.GetSettingsAsync(TestData.Gen2Running.Id);
        Assert.Equal(@"D:\ISO\tools.iso", stored.Drives.Single(d => d.Id == dvd.Id).MediaPath);

        await service.ApplyAsync(stored, RemovableDevices.WithDvdMedia(stored, dvd.Id, string.Empty));
        stored = await service.GetSettingsAsync(TestData.Gen2Running.Id);
        Assert.Equal(string.Empty, stored.Drives.Single(d => d.Id == dvd.Id).MediaPath);
    }

    /// <summary>
    /// The floppy entry inserts, creates and ejects a virtual floppy disk while the virtual machine runs.
    /// Only the floppy drive changes.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task FloppyInsertCreateAndEject()
    {
        DemoVmSettingsService service = TestData.Service();
        VmHardwareSettings original = await service.GetSettingsAsync(TestData.Gen1Off.Id) with { State = VmState.Running };
        Assert.Equal("Floppy: Empty", RemovableDevices.FloppyText(original.Floppy!));

        VmHardwareSettings created = RemovableDevices.WithFloppyMedia(original, @" D:\Floppy\new.vfd ", createNew: true);
        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(original, created);
        Assert.True(plan.ChangedFloppy!.Value.New.CreateNew);
        Assert.Equal(@"D:\Floppy\new.vfd", plan.ChangedFloppy.Value.New.MediaPath);
        Assert.Empty(plan.ChangedDrives);

        await service.ApplyAsync(original, created);
        VmHardwareSettings stored = await service.GetSettingsAsync(TestData.Gen1Off.Id);
        Assert.Equal("Floppy: new.vfd", RemovableDevices.FloppyText(stored.Floppy!));
        Assert.False(stored.Floppy!.CreateNew);

        VmHardwareSettings ejected = RemovableDevices.WithFloppyMedia(stored, string.Empty, createNew: true);
        Assert.False(ejected.Floppy!.CreateNew);
        await service.ApplyAsync(stored, ejected);
        Assert.Equal(string.Empty, (await service.GetSettingsAsync(TestData.Gen1Off.Id)).Floppy!.MediaPath);
    }

    /// <summary>
    /// A generation 2 virtual machine has no floppy drive, so the floppy change is refused.
    /// </summary>
    [Fact]
    public void FloppyNeedsGeneration1()
    {
        VmHardwareSettings gen2 = TestData.Settings(TestData.Gen2Off);
        Assert.Throws<ArgumentException>(() => RemovableDevices.WithFloppyMedia(gen2, @"D:\a.vfd"));
    }

    /// <summary>
    /// Connect and disconnect change only the switch of the network adapter.
    /// </summary>
    [Fact]
    public void ConnectAndDisconnectAdapter()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Running);
        NetworkAdapterSettings adapter = settings.NetworkAdapters[0];
        string other = settings.AvailableSwitches.First(s => s != adapter.SwitchName);

        VmHardwareSettings moved = RemovableDevices.WithSwitch(settings, adapter.Id, other);
        Assert.Equal(other, moved.NetworkAdapters[0].SwitchName);
        Assert.Equal($"{adapter.Name}: {other}", RemovableDevices.AdapterText(moved.NetworkAdapters[0]));

        VmHardwareSettings cut = RemovableDevices.WithSwitch(settings, adapter.Id, string.Empty);
        Assert.Equal($"{adapter.Name}: {RemovableDevices.NotConnectedText}", RemovableDevices.AdapterText(cut.NetworkAdapters[0]));
        Assert.Equal(adapter.MacAddress, cut.NetworkAdapters[0].MacAddress);
    }

    /// <summary>
    /// A drive or adapter that is not in the settings is refused. A hard disk is not a DVD drive.
    /// </summary>
    [Fact]
    public void UnknownDevicesAreRefused()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        DriveSettings disk = settings.Drives.First(d => d.Kind == DriveKind.HardDisk);

        Assert.Throws<ArgumentException>(() => RemovableDevices.WithDvdMedia(settings, disk.Id, @"D:\x.iso"));
        Assert.Throws<ArgumentException>(() => RemovableDevices.WithDvdMedia(settings, "missing", @"D:\x.iso"));
        Assert.Throws<ArgumentException>(() => RemovableDevices.WithSwitch(settings, "missing", "Default Switch"));
    }

    /// <summary>
    /// The dialog shows the saved values, and OK gives them back without a change to the monitor layout.
    /// Default resources are kept as null.
    /// </summary>
    [Fact]
    public void SessionDialogRoundTrips()
    {
        var saved = new VmDisplaySettings
        {
            MonitorLayout = "1,0",
            EnhancedSession = true,
            Resolution = "1366x768",
            Resources = new ConsoleResources(Drives: true, Audio: AudioPlayback.DoNotPlay),
        };

        var dialog = new ConsoleSessionSettingsViewModel("VM", saved);
        Assert.True(dialog.EnhancedSession);
        Assert.True(dialog.UseFixedResolution);
        Assert.Equal(new SessionResolution(1366, 768), dialog.Resolution);
        Assert.True(dialog.Drives);
        Assert.Equal(AudioPlayback.DoNotPlay, dialog.Audio);
        Assert.Equal(saved, dialog.ToSettings());

        dialog.FitToWindow = true;
        dialog.Drives = false;
        dialog.Audio = AudioPlayback.ThisComputer;
        VmDisplaySettings changed = dialog.ToSettings();
        Assert.Null(changed.Resolution);
        Assert.Null(changed.Resources);
        Assert.Equal("1,0", changed.MonitorLayout);
    }

    /// <summary>
    /// A saved resolution that is not a preset shows in the list, so that the dialog can select it.
    /// </summary>
    [Fact]
    public void SessionDialogKeepsCustomResolution()
    {
        var dialog = new ConsoleSessionSettingsViewModel("VM", new VmDisplaySettings { Resolution = "1000x700" });
        Assert.Contains(new SessionResolution(1000, 700), dialog.Resolutions);
        Assert.Equal("1000x700", dialog.ToSettings().Resolution);

        var fit = new ConsoleSessionSettingsViewModel("VM", new VmDisplaySettings());
        Assert.True(fit.FitToWindow);
        Assert.Equal(SessionResolution.Presets, fit.Resolutions);
    }

    /// <summary>
    /// Session values move to other settings, and the monitor layout and the Unity programs stay.
    /// </summary>
    [Fact]
    public void SessionValuesKeepLayoutAndPrograms()
    {
        VmDisplaySettings disk = new VmDisplaySettings { MonitorLayout = "0,1" }.WithRecent(new SeamlessProgram("app", @"C:\app.exe"));
        var console = new VmDisplaySettings
        {
            MonitorLayout = "2",
            EnhancedSession = true,
            AutofitGuest = false,
            HostMouseInput = true,
            ScaleMode = DisplayScaleMode.FreeStretch,
            Resolution = "1280x720",
            Resources = new ConsoleResources(Printers: false),
        };

        VmDisplaySettings merged = HostViewModel.WithSessionValues(disk, console);
        Assert.Equal("0,1", merged.MonitorLayout);
        Assert.Equal(disk.RecentPrograms, merged.RecentPrograms);
        Assert.True(merged.EnhancedSession);
        Assert.False(merged.AutofitGuest);
        Assert.True(merged.HostMouseInput);
        Assert.Equal(DisplayScaleMode.FreeStretch, merged.ScaleMode);
        Assert.Equal("1280x720", merged.Resolution);
        Assert.Equal(console.Resources, merged.Resources);
    }

    /// <summary>
    /// The .rdp file of an enhanced session has the resources. A basic session has only the Windows key setting.
    /// </summary>
    [Fact]
    public void RdpFileHasResources()
    {
        string id = Guid.NewGuid().ToString();
        string enhanced = RemoteConsoleFile.Build("hv01", id, true, new ConsoleResources(Drives: true));
        Assert.Contains($"pcb:s:{id};EnhancedMode=1", enhanced);
        Assert.Contains("drivestoredirect:s:*", enhanced);
        Assert.Contains("redirectprinters:i:1", enhanced);

        string basic = RemoteConsoleFile.Build("hv01", id, false);
        Assert.DoesNotContain("drivestoredirect", basic);
        Assert.Contains("keyboardhook:i:2", basic);
    }
}
