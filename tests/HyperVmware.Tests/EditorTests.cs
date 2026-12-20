using HyperVmware.Models.Settings;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels.Settings;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for <see cref="VmSettingsEditor"/> and the settings pages.
/// </summary>
public sealed class EditorTests
{
    /// <summary>
    /// The pages give back the same settings when the user changes nothing. Then the plan is empty.
    /// </summary>
    /// <param name="generation">The generation of the sample virtual machine.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void UneditedSettingsRoundTrip(int generation)
    {
        VmHardwareSettings settings = TestData.Settings(generation == 1 ? TestData.Gen1Off : TestData.Gen2Off);
        var editor = new VmSettingsEditor(settings);

        Assert.Empty(editor.Validate());
        Assert.True(VmSettingsChangePlan.Create(settings, editor.Build()).IsEmpty);
    }

    /// <summary>
    /// Generation 1 has no Security page. Generation 2 has one.
    /// </summary>
    [Fact]
    public void SecurityPageOnlyForGeneration2()
    {
        Assert.DoesNotContain(new VmSettingsEditor(TestData.Settings(TestData.Gen1Off)).OptionsPages, p => p is SecurityPageViewModel);
        Assert.Contains(new VmSettingsEditor(TestData.Settings(TestData.Gen2Off)).OptionsPages, p => p is SecurityPageViewModel);
    }

    /// <summary>
    /// A page edit goes into the built settings.
    /// </summary>
    [Fact]
    public void PageEditsAreBuilt()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        var editor = new VmSettingsEditor(settings);
        editor.HardwarePages.OfType<ProcessorPageViewModel>().Single().Count = 8;
        editor.HardwarePages.OfType<MemoryPageViewModel>().Single().StartupMB = 8192;
        editor.OptionsPages.OfType<IntegrationServicesPageViewModel>().Single().Services[0].Enabled = false;

        VmHardwareSettings built = editor.Build();
        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(settings, built);
        Assert.Equal(8, built.Processor.Count);
        Assert.Equal(8192, built.Memory.StartupMB);
        Assert.True(plan.ProcessorChanged);
        Assert.True(plan.MemoryChanged);
        Assert.Single(plan.ChangedIntegrationServices);
        Assert.False(plan.SystemChanged);
    }

    /// <summary>
    /// A new hard disk on generation 2 goes to the first free SCSI location and has a default path and size.
    /// </summary>
    [Fact]
    public void NewHardDiskUsesFreeScsiLocation()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen2Off));
        var page = Assert.IsType<HardDiskPageViewModel>(editor.Add(AddableDevice.NewHardDisk));

        Assert.Same(page, editor.SelectedPage);
        Assert.Equal("SCSI 0:2", page.Node.Text);
        Assert.True(page.CreateNew);
        Assert.EndsWith(".vhdx", page.MediaPath, StringComparison.Ordinal);
        Assert.Null(page.Error);

        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(editor.Original, editor.Build());
        DriveSettings added = Assert.Single(plan.AddedDrives);
        Assert.Equal(127L << 30, added.NewDiskBytes);
    }

    /// <summary>
    /// A new DVD drive on generation 1 goes to the free IDE location.
    /// </summary>
    [Fact]
    public void NewDvdOnGeneration1UsesIde()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen1Off));
        var page = Assert.IsType<DvdDrivePageViewModel>(editor.Add(AddableDevice.DvdDrive));
        Assert.Equal(ControllerKind.Ide, page.Node.Controller.Kind);
        Assert.Equal("IDE 0:1", page.Node.Text);
    }

    /// <summary>
    /// When the IDE locations are all used, a new generation 1 DVD drive cannot go to SCSI.
    /// </summary>
    [Fact]
    public void Generation1DvdNeverUsesScsi()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen1Off));
        editor.Add(AddableDevice.DvdDrive);
        editor.Add(AddableDevice.DvdDrive);
        Assert.False(editor.CanAdd(AddableDevice.DvdDrive));
        Assert.True(editor.CanAdd(AddableDevice.NewHardDisk));
    }

    /// <summary>
    /// When the SCSI controller is full, a new drive also adds a new SCSI controller.
    /// </summary>
    [Fact]
    public void FullControllerAddsController()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen2Off));
        for (int i = 0; i < 62; i++)
        {
            editor.Add(AddableDevice.ExistingHardDisk);
        }

        Assert.Single(editor.HardwarePages.OfType<ScsiControllerPageViewModel>());
        var page = Assert.IsType<HardDiskPageViewModel>(editor.Add(AddableDevice.ExistingHardDisk));
        Assert.Equal(2, editor.HardwarePages.OfType<ScsiControllerPageViewModel>().Count());
        Assert.Equal("SCSI 1:0", page.Node.Text);
    }

    /// <summary>
    /// A controller with drives cannot be removed. After its drives are removed, it can be removed.
    /// </summary>
    [Fact]
    public void ControllerWithDrivesIsNotRemoved()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen2Off));
        ScsiControllerPageViewModel controller = editor.HardwarePages.OfType<ScsiControllerPageViewModel>().Single();
        Assert.False(editor.Remove(controller));

        foreach (DrivePageViewModel drive in editor.HardwarePages.OfType<DrivePageViewModel>().ToList())
        {
            Assert.True(editor.Remove(drive));
        }

        Assert.True(editor.Remove(controller));
        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(editor.Original, editor.Build());
        Assert.Single(plan.RemovedControllers);
        Assert.Equal(2, plan.RemovedDrives.Count);
    }

    /// <summary>
    /// A new existing-disk drive without a path is an error. A path with a wrong extension is an error.
    /// </summary>
    [Fact]
    public void HardDiskPathIsValidated()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen2Off));
        var page = Assert.IsType<HardDiskPageViewModel>(editor.Add(AddableDevice.ExistingHardDisk));
        Assert.NotNull(page.Error);

        page.MediaPath = @"C:\disk.img";
        Assert.Contains(".vhdx", page.Error, StringComparison.Ordinal);

        page.MediaPath = @"C:\disk.vhdx";
        Assert.Null(page.Error);
    }

    /// <summary>
    /// Expand needs a size that is more than the current size.
    /// </summary>
    [Fact]
    public void ExpandMustGrow()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen2Off));
        HardDiskPageViewModel disk = editor.HardwarePages.OfType<HardDiskPageViewModel>().First();
        Assert.True(disk.CanExpand);

        disk.ExpandToGB = 100;
        Assert.NotNull(disk.Error);

        disk.ExpandToGB = 200;
        Assert.Null(disk.Error);
        Assert.Equal(200L << 30, editor.Build().Drives.First(d => d.Id == disk.Id).ExpandToBytes);
    }

    /// <summary>
    /// The memory page refuses an odd size and a dynamic range that does not include the startup memory.
    /// </summary>
    [Fact]
    public void MemoryIsValidated()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen2Off));
        MemoryPageViewModel memory = editor.HardwarePages.OfType<MemoryPageViewModel>().Single();

        memory.StartupMB = 4097;
        Assert.NotNull(memory.Error);

        memory.StartupMB = 4096;
        memory.DynamicMemory = true;
        memory.MinimumMemoryMB = 8192;
        Assert.NotNull(memory.Error);

        memory.MinimumMemoryMB = 512;
        memory.MaximumMemoryMB = 16384;
        Assert.Null(memory.Error);
        Assert.Contains("(dynamic)", memory.Summary, StringComparison.Ordinal);
    }

    /// <summary>
    /// The processor page refuses a reserve above the limit and a count above the generation maximum.
    /// </summary>
    [Fact]
    public void ProcessorIsValidated()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen1Off));
        ProcessorPageViewModel cpu = editor.HardwarePages.OfType<ProcessorPageViewModel>().Single();

        cpu.Count = 65;
        Assert.NotNull(cpu.Error);
        cpu.Count = 64;
        Assert.Null(cpu.Error);

        cpu.ReservePercent = 50;
        cpu.LimitPercent = 40;
        Assert.NotNull(cpu.Error);
    }

    /// <summary>
    /// The processor page reads and writes the processor compatibility for older operating systems (LimitCPUID),
    /// and a change of the value is a processor change.
    /// </summary>
    [Fact]
    public void ProcessorCompatibilityForOlderOperatingSystems()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen1Off);
        var editor = new VmSettingsEditor(settings);
        ProcessorPageViewModel cpu = editor.HardwarePages.OfType<ProcessorPageViewModel>().Single();
        Assert.False(cpu.CompatibilityForOlderOperatingSystems);

        cpu.CompatibilityForOlderOperatingSystems = true;
        VmHardwareSettings built = editor.Build();

        Assert.True(built.Processor.CompatibilityForOlderOperatingSystems);
        Assert.True(VmSettingsChangePlan.Create(settings, built).ProcessorChanged);
    }

    /// <summary>
    /// The network adapter page validates the MAC address and the VLAN, and builds the port features.
    /// </summary>
    [Fact]
    public void NetworkAdapterIsValidatedAndBuilt()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen2Off));
        NetworkAdapterPageViewModel nic = editor.HardwarePages.OfType<NetworkAdapterPageViewModel>().Single();

        nic.StaticMac = true;
        nic.MacAddressText = "01-00-5E-00-00-01";
        Assert.NotNull(nic.Error);
        nic.MacAddressText = "00-15-5D-AA-BB-CC";
        Assert.Null(nic.Error);

        nic.VlanEnabled = true;
        nic.VlanId = 5000;
        Assert.NotNull(nic.Error);
        nic.VlanId = 42;
        nic.SwitchName = NetworkAdapterPageViewModel.NotConnected;
        nic.DhcpGuard = true;

        NetworkAdapterSettings built = editor.Build().NetworkAdapters.Single();
        Assert.Equal("00155DAABBCC", built.MacAddress);
        Assert.Equal(42, built.VlanId);
        Assert.Equal(string.Empty, built.SwitchName);
        Assert.True(built.DhcpGuard);
        Assert.Single(VmSettingsChangePlan.Create(editor.Original, editor.Build()).ChangedAdapters);
    }

    /// <summary>
    /// The firmware page moves boot entries and the move is a system change.
    /// </summary>
    [Fact]
    public void BootOrderMoves()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen1Off));
        FirmwarePageViewModel firmware = editor.OptionsPages.OfType<FirmwarePageViewModel>().Single();
        BootEntry first = firmware.BootOrder[0];

        firmware.SelectedBoot = first;
        Assert.False(firmware.MoveUpCommand.CanExecute(null));
        firmware.MoveDownCommand.Execute(null);

        Assert.Equal(first, firmware.BootOrder[1]);
        Assert.Equal("BIOS", firmware.Summary);
        Assert.True(VmSettingsChangePlan.Create(editor.Original, editor.Build()).SystemChanged);
    }

    /// <summary>
    /// While the virtual machine runs, locked pages are read-only and only hot-pluggable devices can be added.
    /// </summary>
    [Fact]
    public void RunningMachineLocksPages()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen2Running));
        Assert.True(editor.IsRunning);
        Assert.True(editor.OptionsPages.OfType<FirmwarePageViewModel>().Single().IsLocked);
        Assert.False(editor.HardwarePages.OfType<ProcessorPageViewModel>().Single().CanEditTopology);
        Assert.False(editor.HardwarePages.OfType<MemoryPageViewModel>().Single().CanEditDynamic);
        Assert.False(editor.CanAdd(AddableDevice.ScsiController));
        Assert.False(editor.CanAdd(AddableDevice.DvdDrive));
        Assert.True(editor.CanAdd(AddableDevice.NewHardDisk));
        Assert.True(editor.CanAdd(AddableDevice.NetworkAdapter));
    }

    /// <summary>
    /// The name cannot be empty.
    /// </summary>
    [Fact]
    public void NameIsRequired()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen2Off));
        editor.OptionsPages.OfType<GeneralPageViewModel>().Single().Name = "  ";
        IReadOnlyList<string> errors = editor.Validate();
        Assert.Single(errors);
        Assert.StartsWith("General:", errors[0], StringComparison.Ordinal);
    }
}
