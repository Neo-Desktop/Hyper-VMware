using HyperVmware.Models.Settings;
using HyperVmware.Networking.FibreChannel;
using HyperVmware.Services;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels.Settings;
using HyperVmware.ViewModels.Storage;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for virtual Fibre Channel: the Fibre Channel adapter page of the settings dialog and the Virtual SAN Manager with the demo services.
/// </summary>
/// <remarks>
/// The demo SAN service keeps its data in static fields. The tests that change it put back what they changed.
/// </remarks>
public sealed class FibreChannelSettingsTests
{
    private static readonly FcAddressRange Range = new("C003FF0000FFFF00", "C003FF2F00A70000", "C003FF2F00A700FF");

    /// <summary>
    /// Gives settings of a virtual machine that is off, on a host with two SANs and the test range.
    /// </summary>
    /// <param name="used">The port names that other virtual machines use.</param>
    /// <returns>The settings.</returns>
    private static VmHardwareSettings Settings(params string[] used) => TestData.Settings(TestData.Gen2Off) with
    {
        HostFibreChannel = new HostFibreChannel(["Fabric A", "Fabric B"], Range, used),
    };

    /// <summary>
    /// Makes sure that an adapter needs a SAN on the host and a virtual machine that is off.
    /// </summary>
    [Fact]
    public void AdapterNeedsSanAndVirtualMachineOff()
    {
        Assert.True(new VmSettingsEditor(Settings()).CanAdd(AddableDevice.FibreChannelAdapter));
        Assert.False(new VmSettingsEditor(TestData.Settings(TestData.Gen2Off) with { HostFibreChannel = HostFibreChannel.None })
            .CanAdd(AddableDevice.FibreChannelAdapter));
        Assert.False(new VmSettingsEditor(TestData.Settings(TestData.Gen2Running) with { HostFibreChannel = Settings().HostFibreChannel })
            .CanAdd(AddableDevice.FibreChannelAdapter));
    }

    /// <summary>
    /// Makes sure that a new adapter gets the first SAN and free names from the range, and that two adapters get different names.
    /// </summary>
    [Fact]
    public void NewAdaptersGetFreeNames()
    {
        var editor = new VmSettingsEditor(Settings("C003FF2F00A70000"));

        var first = Assert.IsType<FibreChannelAdapterPageViewModel>(editor.Add(AddableDevice.FibreChannelAdapter));
        var second = Assert.IsType<FibreChannelAdapterPageViewModel>(editor.Add(AddableDevice.FibreChannelAdapter));

        Assert.Equal("Fabric A", first.SanName);
        Assert.Equal("C003FF2F00A70001", first.Addresses.PortA);
        Assert.Equal("C003FF2F00A70002", first.Addresses.PortB);
        Assert.Equal("C003FF2F00A70003", second.Addresses.PortA);
        Assert.Empty(editor.Validate());

        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(editor.Original, editor.Build());
        Assert.Equal(2, plan.AddedFibreChannelAdapters.Count);
    }

    /// <summary>
    /// Makes sure that the page refuses a bad name and a port name that a different page uses.
    /// </summary>
    [Fact]
    public void PageFindsBadAndDuplicateNames()
    {
        var editor = new VmSettingsEditor(Settings());
        var first = Assert.IsType<FibreChannelAdapterPageViewModel>(editor.Add(AddableDevice.FibreChannelAdapter));
        var second = Assert.IsType<FibreChannelAdapterPageViewModel>(editor.Add(AddableDevice.FibreChannelAdapter));

        first.PortA = "12345";
        Assert.NotNull(first.Error);

        first.CreateAddresses();
        Assert.Null(first.Error);
        second.PortA = first.PortB;
        Assert.Contains("same WWPN", second.Error, StringComparison.Ordinal);
    }

    /// <summary>
    /// Makes sure that the demo service keeps a new adapter, connects it and gives it names.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task DemoServiceKeepsAdapter()
    {
        DemoVmSettingsService service = TestData.Service();
        VmHardwareSettings original = await service.GetSettingsAsync(TestData.Gen2Off.Id);
        var adapter = new FibreChannelAdapterSettings(DeviceIds.NewId(), null, "Production SAN", FcAddressSet.Automatic);

        await service.ApplyAsync(original, original with { FibreChannelAdapters = [adapter] });
        VmHardwareSettings read = await service.GetSettingsAsync(TestData.Gen2Off.Id);

        FibreChannelAdapterSettings kept = Assert.Single(read.FibreChannelAdapters);
        Assert.False(DeviceIds.IsNew(kept.Id));
        Assert.NotNull(kept.ConnectionId);
        Assert.False(kept.Addresses.IsAutomatic);
        Assert.Empty(kept.Addresses.Validate());
    }

    /// <summary>
    /// Makes sure that the Virtual SAN Manager makes, changes and removes a SAN with the demo service.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task SanManagerAppliesChanges()
    {
        var manager = new VirtualSanManagerViewModel(new DemoVirtualSanService());
        await manager.LoadAsync();
        Assert.True(manager.HasPorts);
        int before = manager.Sans.Count;

        manager.AddCommand.Execute(null);
        VirtualSanItemViewModel added = manager.SelectedSan!;
        added.Name = "Test SAN";
        Assert.False(await manager.ApplyAsync());
        Assert.Contains("one or more Fibre Channel ports", manager.ErrorText, StringComparison.Ordinal);

        added.Ports.Single(p => p.Port.Id == DemoVirtualSanService.Ports[1].Id).IsSelected = true;
        Assert.True(await manager.ApplyAsync(), manager.ErrorText);
        Assert.Equal(before + 1, manager.Sans.Count);
        Assert.Contains("Test SAN", DemoVirtualSanService.SanNames);

        manager.SelectedSan = manager.Sans.Single(s => s.Name == "Test SAN");
        manager.RemoveCommand.Execute(null);
        Assert.True(await manager.ApplyAsync(), manager.ErrorText);
        Assert.DoesNotContain("Test SAN", DemoVirtualSanService.SanNames);
    }

    /// <summary>
    /// Makes sure that a port that a different SAN uses cannot go into a second SAN.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task SanManagerRefusesSharedPort()
    {
        var manager = new VirtualSanManagerViewModel(new DemoVirtualSanService());
        await manager.LoadAsync();
        string used = manager.Sans[0].Ports.First(p => p.IsSelected).Port.Id;

        manager.AddCommand.Execute(null);
        manager.SelectedSan!.Ports.Single(p => p.Port.Id == used).IsSelected = true;

        Assert.False(await manager.ApplyAsync());
        Assert.Contains("only one virtual SAN", manager.ErrorText, StringComparison.Ordinal);
    }
}
