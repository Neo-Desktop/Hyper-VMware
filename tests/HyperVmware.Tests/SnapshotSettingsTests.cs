using HyperVmware.Models;
using HyperVmware.Models.Settings;
using HyperVmware.ViewModels.Settings;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the settings dialog with the settings of a snapshot, and for the limits that follow the host.
/// </summary>
public sealed class SnapshotSettingsTests
{
    /// <summary>
    /// The settings of a snapshot are read-only: no page can change, and no device can be added or removed.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task SnapshotSettingsAreReadOnly()
    {
        var snapshot = new VmSnapshotInfo("Microsoft:5D3B0E5E-0000-0000-0000-000000000001", "Before update", DateTime.Now, null);
        var dialog = new VmSettingsDialogViewModel(TestData.Service(), TestData.Gen2Running.Id, TestData.Gen2Running.Name, snapshot);
        Assert.True(await dialog.LoadAsync());

        VmSettingsEditor editor = dialog.Editor!;
        Assert.True(dialog.IsReadOnly);
        Assert.False(dialog.IsRunning);
        Assert.Contains("Before update", dialog.Title, StringComparison.Ordinal);
        Assert.All(editor.AllPages, p => Assert.False(p.IsEditable));
        Assert.All(editor.AllPages, p => Assert.False(p.NeedsPowerOff));
        Assert.All(editor.HardwarePages.OfType<DevicePageViewModel>(), p => Assert.False(p.CanRemove));
        Assert.All(Enum.GetValues<AddableDevice>(), kind => Assert.False(editor.CanAdd(kind)));
        Assert.DoesNotContain(editor.OptionsPages, p => p is AutoProtectPageViewModel);
    }

    /// <summary>
    /// The processor and memory pages accept the values that the host supports for the generation.
    /// </summary>
    /// <param name="generation">The generation.</param>
    /// <param name="processors">The largest number of processors.</param>
    /// <param name="memoryTB">The largest memory in terabytes.</param>
    [Theory]
    [InlineData(1, 64, 1)]
    [InlineData(2, 2048, 240)]
    public void LimitsFollowTheHost(int generation, int processors, long memoryTB)
    {
        var editor = new VmSettingsEditor(TestData.Settings(generation == 1 ? TestData.Gen1Off : TestData.Gen2Off));
        ProcessorPageViewModel cpu = editor.HardwarePages.OfType<ProcessorPageViewModel>().Single();
        MemoryPageViewModel memory = editor.HardwarePages.OfType<MemoryPageViewModel>().Single();
        memory.DynamicMemory = false;
        memory.StartupMB = memoryTB * 1024 * 1024;
        cpu.Count = processors;
        Assert.Empty(editor.Validate());

        cpu.Count = processors + 1;
        memory.StartupMB += 2;
        Assert.Equal(2, editor.Validate().Count);
    }
}
