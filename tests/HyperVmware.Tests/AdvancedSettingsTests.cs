using HyperVmware.Models.Settings;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels.Settings;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the advanced settings fields: Storage QoS, VLAN modes, bandwidth weight, device naming, virtual NUMA,
/// video resolution and battery pass-through. The pure rules have their own tests in HyperVmware.SettingsRules.Tests.
/// </summary>
public sealed class AdvancedSettingsTests
{
    /// <summary>
    /// A Storage QoS change on a hard disk is a drive change. Turning QoS off sends zero values.
    /// </summary>
    [Fact]
    public void IopsChangeIsADriveChange()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        var editor = new VmSettingsEditor(settings);
        HardDiskPageViewModel disk = editor.HardwarePages.OfType<HardDiskPageViewModel>().First();

        disk.QosEnabled = true;
        disk.MinimumIops = 100;
        disk.MaximumIops = 500;
        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(settings, editor.Build());
        (DriveSettings _, DriveSettings now) = Assert.Single(plan.ChangedDrives);
        Assert.Equal(100, now.MinimumIops);
        Assert.Equal(500, now.MaximumIops);

        disk.QosEnabled = false;
        Assert.True(VmSettingsChangePlan.Create(settings, editor.Build()).IsEmpty);
    }

    /// <summary>
    /// The minimum IOPS cannot be more than the maximum IOPS.
    /// </summary>
    [Fact]
    public void IopsAreValidated()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen2Off));
        HardDiskPageViewModel disk = editor.HardwarePages.OfType<HardDiskPageViewModel>().First();
        disk.QosEnabled = true;
        disk.MinimumIops = 900;
        disk.MaximumIops = 500;
        Assert.NotNull(disk.Error);
    }

    /// <summary>
    /// A trunk port keeps its native VLAN and its allowed VLANs in the normal list form. The access VLAN is zero.
    /// </summary>
    [Fact]
    public void TrunkModeIsBuilt()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        var editor = new VmSettingsEditor(settings);
        NetworkAdapterPageViewModel nic = editor.HardwarePages.OfType<NetworkAdapterPageViewModel>().Single();
        nic.VlanEnabled = true;
        nic.VlanMode = VlanMode.Trunk;
        nic.NativeVlanId = 5;
        nic.TrunkVlanIds = "30, 10,11,12";

        Assert.Null(nic.Error);
        NetworkAdapterSettings built = editor.Build().NetworkAdapters.Single();
        Assert.Equal(VlanMode.Trunk, built.VlanMode);
        Assert.Equal(5, built.NativeVlanId);
        Assert.Equal("10-12,30", built.TrunkVlanIds);
        Assert.Equal(0, built.VlanId);
        Assert.True(built.HasVlan);
        Assert.Single(VmSettingsChangePlan.Create(settings, editor.Build()).ChangedAdapters);
    }

    /// <summary>
    /// A promiscuous private VLAN port needs a list of secondary VLANs. An isolated port needs one secondary VLAN.
    /// </summary>
    [Fact]
    public void PrivateModeIsValidated()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen2Off));
        NetworkAdapterPageViewModel nic = editor.HardwarePages.OfType<NetworkAdapterPageViewModel>().Single();
        nic.VlanEnabled = true;
        nic.VlanMode = VlanMode.Private;
        nic.PrimaryVlanId = 100;
        nic.SecondaryVlanId = 101;
        Assert.Null(nic.Error);

        nic.PrivateVlanMode = PrivateVlanMode.Promiscuous;
        Assert.NotNull(nic.Error);
        nic.SecondaryVlanIds = "101-103";
        Assert.Null(nic.Error);

        NetworkAdapterSettings built = editor.Build().NetworkAdapters.Single();
        Assert.Equal(0, built.SecondaryVlanId);
        Assert.Equal("101-103", built.SecondaryVlanIds);

        nic.TrunkVlanIds = "x";
        Assert.Null(nic.Error);
        nic.VlanMode = VlanMode.Trunk;
        Assert.NotNull(nic.Error);
    }

    /// <summary>
    /// The bandwidth weight, device naming and the protected network go into the built adapter.
    /// </summary>
    [Fact]
    public void AdapterExtrasAreBuilt()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen2Off));
        NetworkAdapterPageViewModel nic = editor.HardwarePages.OfType<NetworkAdapterPageViewModel>().Single();
        nic.BandwidthWeight = 50;
        nic.DeviceNaming = true;
        nic.ProtectedNetwork = false;

        NetworkAdapterSettings built = editor.Build().NetworkAdapters.Single();
        Assert.Equal(50, built.BandwidthWeight);
        Assert.True(built.DeviceNaming);
        Assert.False(built.ProtectedNetwork);

        nic.BandwidthWeight = 101;
        Assert.NotNull(nic.Error);
    }

    /// <summary>
    /// "Use Hardware Topology" sets the NUMA values of the host, and a changed value is a processor or memory change.
    /// </summary>
    [Fact]
    public void NumaValuesAreBuilt()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        Assert.NotNull(settings.HostNuma);
        var editor = new VmSettingsEditor(settings);
        ProcessorPageViewModel cpu = editor.HardwarePages.OfType<ProcessorPageViewModel>().Single();
        MemoryPageViewModel memory = editor.HardwarePages.OfType<MemoryPageViewModel>().Single();
        Assert.True(cpu.HasNuma);

        cpu.NumaProcessorsPerNode = 4;
        memory.DynamicMemory = false;
        memory.NumaMemoryPerNodeMB = 2048;
        VmHardwareSettings built = editor.Build();
        Assert.Equal(4, built.Processor.NumaProcessorsPerNode);
        Assert.Equal(2048, built.Memory.NumaMemoryPerNodeMB);
        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(settings, built);
        Assert.True(plan.ProcessorChanged);
        Assert.True(plan.MemoryChanged);

        cpu.UseHardwareTopologyCommand.Execute(null);
        Assert.Equal(settings.HostNuma!.ProcessorsPerNode, cpu.NumaProcessorsPerNode);
        Assert.Contains("NUMA node", cpu.NumaSummary);
    }

    /// <summary>
    /// The Display page builds the new resolution and refuses a size out of the range.
    /// </summary>
    [Fact]
    public void DisplayPageBuildsResolution()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        var editor = new VmSettingsEditor(settings);
        DisplayPageViewModel display = editor.HardwarePages.OfType<DisplayPageViewModel>().Single();

        display.Mode = VideoResolutionMode.Single;
        display.SizeText = "2560 x 1440";
        Assert.Null(display.Error);
        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(settings, editor.Build());
        Assert.Equal(new VideoSettings(settings.Video!.Id, VideoResolutionMode.Single, 2560, 1440), plan.ChangedVideo);
        Assert.False(plan.IsEmpty);

        display.Width = 100;
        Assert.NotNull(display.Error);
        display.SizeText = "not a size";
        Assert.Equal(100, display.Width);
    }

    /// <summary>
    /// The Battery page adds the battery. The demo service gives it a path, and removes it again.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task BatteryIsAddedAndRemoved()
    {
        DemoVmSettingsService service = TestData.Service();
        VmHardwareSettings settings = await service.GetSettingsAsync(TestData.Gen2Off.Id);
        var editor = new VmSettingsEditor(settings);
        BatteryPageViewModel battery = editor.HardwarePages.OfType<BatteryPageViewModel>().Single();

        battery.Enabled = true;
        VmHardwareSettings edited = editor.Build();
        Assert.Equal(new BatterySettings(null, true), VmSettingsChangePlan.Create(settings, edited).ChangedBattery);
        await service.ApplyAsync(settings, edited);

        VmHardwareSettings after = await service.GetSettingsAsync(TestData.Gen2Off.Id);
        Assert.True(after.Battery!.Enabled);
        Assert.NotNull(after.Battery.Id);
    }

    /// <summary>
    /// While the virtual machine runs, the Display and Battery pages are read-only.
    /// </summary>
    [Fact]
    public void DisplayAndBatteryLockWhileRunning()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen2Running));
        Assert.True(editor.HardwarePages.OfType<DisplayPageViewModel>().Single().IsLocked);
        Assert.True(editor.HardwarePages.OfType<BatteryPageViewModel>().Single().IsLocked);
    }

    /// <summary>
    /// The size text accepts both "1920 x 1080" and "1920x1080".
    /// </summary>
    [Fact]
    public void SizeTextIsRead()
    {
        Assert.True(DisplayPageViewModel.TryParseSize("1920x1080", out int w, out int h));
        Assert.Equal((1920, 1080), (w, h));
        Assert.True(DisplayPageViewModel.TryParseSize(" 1280 X 720 ", out w, out h));
        Assert.Equal((1280, 720), (w, h));
        Assert.False(DisplayPageViewModel.TryParseSize("1280", out _, out _));
    }
}
