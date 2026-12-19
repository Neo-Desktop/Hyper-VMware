using HyperVmware.Models.Settings;
using HyperVmware.Models.Snapshots;
using HyperVmware.Services.Settings;
using HyperVmware.Services.Snapshots;
using HyperVmware.ViewModels.Settings;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the AutoProtect page of the settings dialog and <see cref="AutoProtectSettingsService"/>.
/// </summary>
public sealed class AutoProtectSettingsTests
{
    /// <summary>
    /// The AutoProtect page is on the Options tab and its edits go into the built settings,
    /// without a change for the host.
    /// </summary>
    [Fact]
    public void PageEditGoesIntoTheSettingsOnly()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        var editor = new VmSettingsEditor(settings);
        AutoProtectPageViewModel page = editor.OptionsPages.OfType<AutoProtectPageViewModel>().Single();
        Assert.Equal("Off", page.Summary);

        page.Enabled = true;
        page.Interval = AutoProtectInterval.HalfHourly;
        page.MaxSnapshots = 5;
        VmHardwareSettings built = editor.Build();

        Assert.Equal(new AutoProtectSettings { Enabled = true, Interval = AutoProtectInterval.HalfHourly, MaxSnapshots = 5 }, built.AutoProtect);
        Assert.True(VmSettingsChangePlan.Create(settings, built).IsEmpty);
        Assert.Equal("Half-hourly, keep 5", page.Summary);
    }

    /// <summary>A maximum out of range is an error only when AutoProtect is on.</summary>
    [Fact]
    public void MaximumIsCheckedWhenOn()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen2Off));
        AutoProtectPageViewModel page = editor.OptionsPages.OfType<AutoProtectPageViewModel>().Single();
        page.MaxSnapshots = 0;
        Assert.False(page.HasError);
        page.Enabled = true;
        Assert.True(page.HasError);
    }

    /// <summary>The decorator writes the AutoProtect settings to the store and reads them back with the host settings.</summary>
    [Fact]
    public async Task DecoratorKeepsTheSettingsOnThisComputer()
    {
        var store = new MemoryAutoProtectStore();
        var service = new AutoProtectSettingsService(TestData.Service(), store, "demo-host");
        VmHardwareSettings original = await service.GetSettingsAsync(TestData.Gen2Off.Id);
        Assert.Equal(AutoProtectSettings.Off, original.AutoProtect);

        var on = new AutoProtectSettings { Enabled = true, Interval = AutoProtectInterval.Hourly };
        await service.ApplyAsync(original, original with { AutoProtect = on });

        Assert.Equal(on, store.Load("demo-host", TestData.Gen2Off.Id));
        Assert.Equal(on, (await service.GetSettingsAsync(TestData.Gen2Off.Id)).AutoProtect);
    }

    /// <summary>A change of the AutoProtect settings only is a change for the dialog, so that Apply saves it.</summary>
    [Fact]
    public async Task DialogSeesAnAutoProtectOnlyChange()
    {
        var store = new MemoryAutoProtectStore();
        var model = new VmSettingsDialogViewModel(new AutoProtectSettingsService(TestData.Service(), store, "h"), TestData.Gen2Off.Id, "Gen2 Off");
        Assert.True(await model.LoadAsync());
        model.Editor!.OptionsPages.OfType<AutoProtectPageViewModel>().Single().Enabled = true;

        Assert.True(await model.ApplyAsync());

        Assert.True(store.Load("h", TestData.Gen2Off.Id).Enabled);
    }
}
