using HyperVmware.Models.Settings;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels.Settings;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the passthrough devices of the settings dialog: GPU partition adapters (GPU-P) and
/// PCI devices with Discrete Device Assignment (DDA).
/// </summary>
public sealed class PassthroughTests
{
    /// <summary>
    /// The passthrough devices can be added only while the virtual machine is off.
    /// </summary>
    [Fact]
    public void PassthroughDevicesNeedVirtualMachineOff()
    {
        var off = new VmSettingsEditor(TestData.Settings(TestData.Gen2Off));
        var running = new VmSettingsEditor(TestData.Settings(TestData.Gen2Running));

        Assert.True(off.CanAdd(AddableDevice.GpuPartition));
        Assert.True(off.CanAdd(AddableDevice.PciDevice));
        Assert.False(running.CanAdd(AddableDevice.GpuPartition));
        Assert.False(running.CanAdd(AddableDevice.PciDevice));
    }

    /// <summary>
    /// A host without partitionable GPUs or dismounted devices cannot add them.
    /// </summary>
    [Fact]
    public void PassthroughDevicesNeedHostDevices()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off) with
        {
            AvailableGpus = Array.Empty<HostGpu>(),
            AvailablePciDevices = Array.Empty<HostPciDevice>(),
        };
        var editor = new VmSettingsEditor(settings);

        Assert.False(editor.CanAdd(AddableDevice.GpuPartition));
        Assert.False(editor.CanAdd(AddableDevice.PciDevice));
    }

    /// <summary>
    /// A new GPU partition goes into the plan, and the built settings get the values that Hyper-V needs:
    /// stop action "turn off", guest-controlled cache types and sufficient MMIO space.
    /// </summary>
    [Fact]
    public void NewGpuPartitionSetsRequirements()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        Assert.NotEqual(StopAction.TurnOff, settings.AutomaticActions.StopAction);
        var editor = new VmSettingsEditor(settings);

        var page = Assert.IsType<GpuPartitionPageViewModel>(editor.Add(AddableDevice.GpuPartition));
        Assert.Same(page, editor.SelectedPage);
        Assert.Null(page.Error);
        Assert.Equal(GpuPartitionPageViewModel.AnyGpu, page.GpuPath);

        VmHardwareSettings built = editor.Build();
        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(settings, built);
        GpuPartitionSettings added = Assert.Single(plan.AddedGpuPartitions);
        Assert.Null(added.Resources);
        Assert.Equal(StopAction.TurnOff, built.AutomaticActions.StopAction);
        Assert.True(built.Mmio.GuestControlledCacheTypes);
        Assert.Equal(PassthroughRequirements.LowMmioGapMB, built.Mmio.LowMmioGapMB);
        Assert.Equal(PassthroughRequirements.HighMmioGapMB, built.Mmio.HighMmioGapMB);
        Assert.True(plan.SystemChanged);
        Assert.True(plan.MmioChanged);
    }

    /// <summary>
    /// Custom partition resources must be in the order minimum, optimal, maximum.
    /// "Use GPU defaults" fills the values of the selected GPU.
    /// </summary>
    [Fact]
    public void CustomGpuResourcesAreValidated()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen2Off));
        var page = (GpuPartitionPageViewModel)editor.Add(AddableDevice.GpuPartition);
        page.GpuPath = page.GpuChoices[1].Value;
        page.CustomResources = true;
        Assert.Null(page.Error);

        page.Resources[0].Minimum = page.Resources[0].Maximum + 1;
        Assert.NotNull(page.Error);
        Assert.StartsWith("VRAM", page.Error, StringComparison.Ordinal);
        Assert.Single(editor.Validate());

        page.UseDefaultsCommand.Execute(null);
        Assert.Null(page.Error);

        GpuPartitionSettings built = Assert.Single(editor.Build().GpuPartitions);
        Assert.Equal(editor.Original.AvailableGpus[0].Path, built.GpuPath);
        Assert.Equal(editor.Original.AvailableGpus[0].Defaults, built.Resources);
    }

    /// <summary>
    /// Each new PCI device uses a different host device. When all host devices are used, no more can be added.
    /// A device that the user deselects is free again for the other pages.
    /// </summary>
    [Fact]
    public void PciDevicesUseDifferentHostDevices()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen2Off));
        int count = editor.Original.AvailablePciDevices.Count;
        Assert.True(count >= 2);

        var pages = Enumerable.Range(0, count).Select(_ => (PciDevicePageViewModel)editor.Add(AddableDevice.PciDevice)).ToList();
        Assert.Equal(count, pages.Select(p => p.DevicePath).Distinct().Count());
        Assert.False(editor.CanAdd(AddableDevice.PciDevice));
        Assert.Single(pages[0].DeviceChoices);

        Assert.True(editor.Remove(pages[1]));
        Assert.True(editor.CanAdd(AddableDevice.PciDevice));
        Assert.Equal(2, pages[0].DeviceChoices.Count);

        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(editor.Original, editor.Build());
        Assert.Equal(count - 1, plan.AddedAssignedDevices.Count);
    }

    /// <summary>
    /// After an apply, the demo service gives back the devices with permanent identifiers. The pages then give the
    /// same settings, so the plan is empty, and an assigned device cannot change.
    /// </summary>
    [Fact]
    public async Task AppliedPassthroughRoundTrips()
    {
        DemoVmSettingsService service = TestData.Service();
        VmHardwareSettings settings = await service.GetSettingsAsync(TestData.Gen2Off.Id);
        var editor = new VmSettingsEditor(settings);
        editor.Add(AddableDevice.GpuPartition);
        editor.Add(AddableDevice.PciDevice);
        await service.ApplyAsync(settings, editor.Build());

        VmHardwareSettings stored = await service.GetSettingsAsync(TestData.Gen2Off.Id);
        Assert.Single(stored.GpuPartitions);
        Assert.Single(stored.AssignedDevices);
        Assert.Equal(StopAction.TurnOff, stored.AutomaticActions.StopAction);

        var again = new VmSettingsEditor(stored);
        Assert.Empty(again.Validate());
        Assert.True(VmSettingsChangePlan.Create(stored, again.Build()).IsEmpty);
        Assert.False(again.HardwarePages.OfType<PciDevicePageViewModel>().Single().CanChooseDevice);
        Assert.True(again.HardwarePages.OfType<GpuPartitionPageViewModel>().Single().CustomResources);

        // Removing the devices keeps the requirements: Hyper-V does not need other values without the devices.
        Assert.True(again.Remove(again.HardwarePages.OfType<GpuPartitionPageViewModel>().Single()));
        Assert.True(again.Remove(again.HardwarePages.OfType<PciDevicePageViewModel>().Single()));
        VmSettingsChangePlan removal = VmSettingsChangePlan.Create(stored, again.Build());
        Assert.Single(removal.RemovedGpuPartitions);
        Assert.Single(removal.RemovedAssignedDevices);
        Assert.False(removal.SystemChanged);
        Assert.False(removal.MmioChanged);
    }

    /// <summary>
    /// The requirements keep MMIO values that are larger than the minimum, and do not change settings without passthrough devices.
    /// </summary>
    [Fact]
    public void RequirementsKeepLargerValues()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        Assert.Same(settings, PassthroughRequirements.Apply(settings));

        VmHardwareSettings large = settings with
        {
            Mmio = new MmioSettings(false, PassthroughRequirements.MaximumLowMmioGapMB, 65536),
            AssignedDevices = new[] { new AssignedDeviceSettings("x", "y", "z") },
        };
        VmHardwareSettings applied = PassthroughRequirements.Apply(large);
        Assert.Equal(new MmioSettings(true, PassthroughRequirements.MaximumLowMmioGapMB, 65536), applied.Mmio);
    }

    /// <summary>
    /// An assignment that exists cannot change on the host, so the plan removes it and adds a new one.
    /// </summary>
    [Fact]
    public void ChangedAssignmentIsRemoveAndAdd()
    {
        var device = new AssignedDeviceSettings("dev:1", "pci:a", "PCIROOT(0)#PCI(0100)");
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off) with { AssignedDevices = new[] { device } };
        VmHardwareSettings edited = settings with { AssignedDevices = new[] { device with { DevicePath = "pci:b" } } };

        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(settings, edited);
        Assert.Equal(device, Assert.Single(plan.RemovedAssignedDevices));
        AssignedDeviceSettings added = Assert.Single(plan.AddedAssignedDevices);
        Assert.Equal("pci:b", added.DevicePath);
        Assert.True(DeviceIds.IsNew(added.Id));
    }

    /// <summary>
    /// The pages of passthrough devices are read-only while the virtual machine runs.
    /// </summary>
    [Fact]
    public void PassthroughPagesLockWhileRunning()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Running) with
        {
            GpuPartitions = new[] { new GpuPartitionSettings("gpu:1", string.Empty, null) },
        };
        var page = new VmSettingsEditor(settings).HardwarePages.OfType<GpuPartitionPageViewModel>().Single();

        Assert.True(page.IsLocked);
        Assert.False(page.CanRemove);
    }
}
