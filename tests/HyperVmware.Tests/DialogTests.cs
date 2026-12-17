using HyperVmware.Models.Settings;
using HyperVmware.ViewModels.Settings;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for <see cref="VmSettingsDialogViewModel"/> with the demo settings service.
/// </summary>
public sealed class DialogTests
{
    /// <summary>
    /// Apply sends the changes and reads the settings again, so the new values show and a second apply has no changes.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task ApplyStoresAndReloads()
    {
        var service = TestData.Service();
        var dialog = new VmSettingsDialogViewModel(service, TestData.Gen2Off.Id, TestData.Gen2Off.Name);
        Assert.True(await dialog.LoadAsync());
        VmSettingsEditor first = dialog.Editor!;

        first.HardwarePages.OfType<ProcessorPageViewModel>().Single().Count = 6;
        dialog.AddCommand.Execute(AddableDevice.NetworkAdapter);
        Assert.True(await dialog.ApplyAsync());

        Assert.NotSame(first, dialog.Editor);
        VmHardwareSettings stored = await service.GetSettingsAsync(TestData.Gen2Off.Id);
        Assert.Equal(6, stored.Processor.Count);
        Assert.Equal(2, stored.NetworkAdapters.Count);
        Assert.DoesNotContain(stored.NetworkAdapters, n => DeviceIds.IsNew(n.Id));
        Assert.Equal(6, dialog.Editor!.HardwarePages.OfType<ProcessorPageViewModel>().Single().Count);
    }

    /// <summary>
    /// Apply with a validation error does not call the service and selects the page with the error.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task ApplyStopsOnValidationError()
    {
        var service = TestData.Service();
        var dialog = new VmSettingsDialogViewModel(service, TestData.Gen2Off.Id, TestData.Gen2Off.Name);
        await dialog.LoadAsync();
        MemoryPageViewModel memory = dialog.Editor!.HardwarePages.OfType<MemoryPageViewModel>().Single();
        dialog.Editor.SelectedPage = dialog.Editor.OptionsPages[0];
        memory.StartupMB = 3;

        Assert.False(await dialog.ApplyAsync());
        Assert.True(dialog.HasError);
        Assert.Same(memory, dialog.Editor.SelectedPage);
        Assert.Equal(4096, (await service.GetSettingsAsync(TestData.Gen2Off.Id)).Memory.StartupMB);
    }

    /// <summary>
    /// The Remove command is available only for a removable device page.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task RemoveCommandFollowsSelection()
    {
        var dialog = new VmSettingsDialogViewModel(TestData.Service(), TestData.Gen2Off.Id, TestData.Gen2Off.Name);
        await dialog.LoadAsync();
        VmSettingsEditor editor = dialog.Editor!;

        editor.SelectedPage = editor.HardwarePages.OfType<MemoryPageViewModel>().Single();
        Assert.False(dialog.RemoveCommand.CanExecute(null));

        editor.SelectedPage = editor.HardwarePages.OfType<NetworkAdapterPageViewModel>().Single();
        Assert.True(dialog.RemoveCommand.CanExecute(null));
        dialog.RemoveCommand.Execute(null);
        Assert.Empty(editor.HardwarePages.OfType<NetworkAdapterPageViewModel>());
    }

    /// <summary>
    /// A missing virtual machine gives an error text, not an exception.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task MissingMachineShowsError()
    {
        var dialog = new VmSettingsDialogViewModel(TestData.Service(), Guid.NewGuid().ToString(), "Missing");
        Assert.False(await dialog.LoadAsync());
        Assert.True(dialog.HasError);
        Assert.Null(dialog.Editor);
    }
}
