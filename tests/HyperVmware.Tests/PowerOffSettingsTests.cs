using HyperVmware.Models.Settings;
using HyperVmware.Models.Snapshots;
using HyperVmware.Services;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels.Settings;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the "When powering off" setting on the Snapshots page and <see cref="PowerOffSettingsService"/>.
/// </summary>
public sealed class PowerOffSettingsTests
{
    /// <summary>The dialog saves a change of this setting only, and the host does not change.</summary>
    [Fact]
    public async Task DialogSavesTheSettingOnThisComputer()
    {
        var store = new MemoryVmStore<PowerOffSettings>();
        var model = new VmSettingsDialogViewModel(new PowerOffSettingsService(TestData.Service(), store, "h"), TestData.Gen2Off.Id, "Gen2 Off");
        Assert.True(await model.LoadAsync());
        CheckpointsPageViewModel page = model.Editor!.OptionsPages.OfType<CheckpointsPageViewModel>().Single();
        Assert.Equal(PowerOffAction.None, page.PowerOffAction);

        page.PowerOffAction = PowerOffAction.Revert;
        Assert.True(VmSettingsChangePlan.Create(model.Editor.Original, model.Editor.Build()).IsEmpty);
        Assert.True(await model.ApplyAsync());

        Assert.Equal(PowerOffAction.Revert, store.Load("h", TestData.Gen2Off.Id).Action);
    }

    /// <summary>The revert shows a caution. A new snapshot shows one only when snapshots are disabled.</summary>
    [Fact]
    public void WarningFollowsTheActionAndTheType()
    {
        var page = new CheckpointsPageViewModel(TestData.Settings(TestData.Gen2Off)) { Type = CheckpointType.Production };
        Assert.Null(page.PowerOffWarning);
        page.PowerOffAction = PowerOffAction.Revert;
        Assert.NotNull(page.PowerOffWarning);
        page.PowerOffAction = PowerOffAction.TakeSnapshot;
        Assert.Null(page.PowerOffWarning);
        page.Type = CheckpointType.Disabled;
        Assert.NotNull(page.PowerOffWarning);
    }
}
