using HyperVmware.Models.Settings;
using HyperVmware.Services.Settings;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for <see cref="VmSettingsChangePlan"/>.
/// </summary>
public sealed class ChangePlanTests
{
    /// <summary>
    /// The same settings give an empty plan.
    /// </summary>
    [Fact]
    public void SameSettingsGiveEmptyPlan()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        Assert.True(VmSettingsChangePlan.Create(settings, settings).IsEmpty);
    }

    /// <summary>
    /// A copy of the boot order with the same items is not a change, but a new order is a change.
    /// </summary>
    [Fact]
    public void BootOrderIsComparedByItems()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        var copy = settings with { Firmware = settings.Firmware with { BootOrder = settings.Firmware.BootOrder.ToList() } };
        Assert.True(VmSettingsChangePlan.Create(settings, copy).IsEmpty);

        var reversed = settings with { Firmware = settings.Firmware with { BootOrder = settings.Firmware.BootOrder.Reverse().ToList() } };
        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(settings, reversed);
        Assert.True(plan.SystemChanged);
        Assert.False(plan.ProcessorChanged);
    }

    /// <summary>
    /// Each section of the settings sets only its own flag.
    /// </summary>
    [Fact]
    public void SectionsSetTheirOwnFlags()
    {
        VmHardwareSettings s = TestData.Settings(TestData.Gen2Off);

        VmSettingsChangePlan cpu = VmSettingsChangePlan.Create(s, s with { Processor = s.Processor with { Count = 8 } });
        Assert.True(cpu.ProcessorChanged);
        Assert.False(cpu.MemoryChanged || cpu.SystemChanged || cpu.SecurityChanged);

        VmSettingsChangePlan mem = VmSettingsChangePlan.Create(s, s with { Memory = s.Memory with { StartupMB = 8192 } });
        Assert.True(mem.MemoryChanged);
        Assert.False(mem.ProcessorChanged);

        VmSettingsChangePlan tpm = VmSettingsChangePlan.Create(s, s with { Security = s.Security with { TpmEnabled = !s.Security.TpmEnabled } });
        Assert.True(tpm.SecurityChanged);

        VmSettingsChangePlan name = VmSettingsChangePlan.Create(s, s with { General = s.General with { Name = "Other" } });
        Assert.True(name.SystemChanged);
    }

    /// <summary>
    /// Devices are matched by identifier: new identifiers are added, missing identifiers are removed, and other differences are changes.
    /// </summary>
    [Fact]
    public void DevicesAreAddedRemovedAndChanged()
    {
        VmHardwareSettings s = TestData.Settings(TestData.Gen2Off);
        DriveSettings disk = s.Drives.First(d => d.Kind == DriveKind.HardDisk);
        DriveSettings dvd = s.Drives.First(d => d.Kind == DriveKind.Dvd);
        var added = new DriveSettings(DeviceIds.NewId(), DriveKind.HardDisk, disk.ControllerId, 5, null, @"C:\new.vhdx") { NewDiskBytes = 1L << 30 };

        var edited = s with
        {
            Drives = new[] { disk, dvd with { MediaPath = @"D:\x.iso" }, added },
            NetworkAdapters = Array.Empty<NetworkAdapterSettings>(),
        };

        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(s, edited);
        Assert.Single(plan.AddedDrives, added);
        Assert.Empty(plan.RemovedDrives);
        Assert.Single(plan.ChangedDrives);
        Assert.Equal(@"D:\x.iso", plan.ChangedDrives[0].New.MediaPath);
        Assert.Single(plan.RemovedAdapters);
        Assert.Empty(plan.AddedAdapters);
    }

    /// <summary>
    /// The plan refuses settings of two different virtual machines.
    /// </summary>
    [Fact]
    public void DifferentVirtualMachinesAreRefused()
    {
        VmHardwareSettings a = TestData.Settings(TestData.Gen2Off);
        VmHardwareSettings b = TestData.Settings(TestData.Gen1Off);
        Assert.Throws<ArgumentException>(() => VmSettingsChangePlan.Create(a, b));
    }
}
