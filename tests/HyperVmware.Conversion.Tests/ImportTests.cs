using HyperVmware.Conversion.Disks;
using HyperVmware.Conversion.Import;
using HyperVmware.Conversion.Model;
using HyperVmware.EasyInstall.GuestOs;
using HyperVmware.EasyInstall.Provisioning;
using DiskCreateType = DiscUtils.Vmdk.DiskCreateType;

namespace HyperVmware.Conversion.Tests;

/// <summary>
/// Tests for <see cref="ForeignImportPlan"/> and <see cref="ForeignVmImporter"/>.
/// </summary>
public sealed class ImportTests
{
    /// <summary>
    /// The plan maps UEFI to generation 2, Secure Boot to the template of the guest, the disks to VHDX files in boot order,
    /// and the adapters to the mapped switches.
    /// </summary>
    [Fact]
    public void PlanMapsHardware()
    {
        ForeignVm vm = SampleVm(uefi: true, family: GuestOsFamily.Ubuntu) with { MemoryMB = 1023, BootDiskLabel = "sata0:1" };
        var settings = new ForeignImportSettings
        {
            Name = "App",
            Location = @"D:\Hyper-V",
            SwitchMap = new Dictionary<string, string?> { ["VM Network"] = "External", ["Backup"] = null },
            KeepMacAddresses = true,
            StartAfterImport = true,
        };

        ForeignImportPlan plan = ForeignImportPlan.Create(vm, settings);

        Assert.Empty(plan.Validate());
        Assert.Equal(2, plan.VmPlan.Generation);
        Assert.Equal(SecureBootTemplate.MicrosoftUefiCertificateAuthority, plan.VmPlan.SecureBoot);
        Assert.Equal(1024, plan.VmPlan.MemoryMB);
        Assert.Equal(2, plan.VmPlan.Processors);
        Assert.False(plan.VmPlan.CreatesDisk);
        Assert.True(plan.VmPlan.StartAfterCreate);
        Assert.Equal(new[] { @"D:\Hyper-V\App\Virtual Hard Disks\App.vhdx", @"D:\Hyper-V\App\Virtual Hard Disks\App_1.vhdx" }, plan.VmPlan.DiskPaths);
        Assert.Equal("sata0:1", plan.Disks[0].Disk.Label);
        Assert.Equal(VhdxDiskConverter.LinuxBlockSize, plan.BlockSize);

        Assert.Equal(
            new[] { new PlannedNetworkAdapter("External", "005056000001", "Network Adapter 1"), new PlannedNetworkAdapter(null, "005056000002", "Network Adapter 2") },
            plan.VmPlan.NetworkAdapters);
        Assert.Contains("Imported from app.vmx", plan.VmPlan.Notes);
    }

    /// <summary>
    /// BIOS gives generation 1 without Secure Boot. The user can change the memory, the processors and the generation.
    /// Without "keep MAC addresses" the adapters get dynamic addresses.
    /// </summary>
    [Fact]
    public void PlanUsesOverrides()
    {
        ForeignVm vm = SampleVm(uefi: false, family: GuestOsFamily.Windows) with { SecureBoot = true };

        ForeignImportPlan bios = ForeignImportPlan.Create(vm, new ForeignImportSettings { Name = "W", Location = @"D:\V" });
        Assert.Equal(1, bios.VmPlan.Generation);
        Assert.Equal(SecureBootTemplate.Off, bios.VmPlan.SecureBoot);
        Assert.All(bios.VmPlan.NetworkAdapters, a => Assert.Null(a.StaticMacAddress));
        Assert.All(bios.VmPlan.NetworkAdapters, a => Assert.Null(a.SwitchName));
        Assert.Equal(VhdxDiskConverter.DefaultBlockSize, bios.BlockSize);

        ForeignImportPlan changed = ForeignImportPlan.Create(vm, new ForeignImportSettings { Name = "W", Location = @"D:\V", Generation = 2, MemoryMB = 8192, Processors = 8 });
        Assert.Equal(2, changed.VmPlan.Generation);
        Assert.Equal(SecureBootTemplate.MicrosoftWindows, changed.VmPlan.SecureBoot);
        Assert.Equal(8192, changed.VmPlan.MemoryMB);
        Assert.Equal(8, changed.VmPlan.Processors);

        ForeignImportPlan boot = ForeignImportPlan.Create(vm, new ForeignImportSettings { Name = "W", Location = @"D:\V", BootDisk = "sata0:1" });
        Assert.Equal(new[] { "sata0:1", "scsi0:0" }, boot.Disks.Select(d => d.Disk.Label));
    }

    /// <summary>
    /// The plan finds bad names, a source without disks and a boot disk that is too large for IDE.
    /// </summary>
    [Fact]
    public void PlanValidates()
    {
        ForeignVm vm = SampleVm(uefi: false, family: GuestOsFamily.Other);
        Assert.NotEmpty(ForeignImportPlan.Create(vm, new ForeignImportSettings { Name = "a:b", Location = @"D:\V" }).Validate());
        Assert.NotEmpty(ForeignImportPlan.Create(vm, new ForeignImportSettings { Name = "a", Location = "relative" }).Validate());
        Assert.Contains("no disk", ForeignImportPlan.Create(vm with { Disks = Array.Empty<ForeignDisk>() }, new ForeignImportSettings { Name = "a", Location = @"D:\V" }).Validate().Single());

        ForeignDisk big = vm.Disks[0] with { CapacityBytes = 3L << 40 };
        IReadOnlyList<string> errors = ForeignImportPlan.Create(vm with { Disks = new[] { big } }, new ForeignImportSettings { Name = "a", Location = @"D:\V" }).Validate();
        Assert.Contains(errors, e => e.Contains("2040 GB", StringComparison.Ordinal));
    }

    /// <summary>
    /// The importer converts each disk to its target, then makes the virtual machine with the converted disks.
    /// </summary>
    [Fact]
    public async Task ImportConvertsDisksAndCreatesVm()
    {
        using var host = new TestHost();
        WriteVmx(host);
        var provisioner = new RecordingProvisioner();
        var importer = new ForeignVmImporter(provisioner, host);

        ForeignVm vm = await importer.LoadAsync(@"D:\src\app.vmx", cancellationToken: TestContext.Current.CancellationToken);
        ForeignImportPlan plan = ForeignImportPlan.Create(vm, new ForeignImportSettings
        {
            Name = "App",
            Location = @"D:\Hyper-V",
            SwitchMap = new Dictionary<string, string?> { ["NAT"] = "Default Switch" },
        });

        var reports = new List<ConversionProgress>();
        ForeignImportResult result = await importer.ImportAsync(plan, new SyncProgress<ConversionProgress>(reports.Add), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("vm-1", result.VmId);
        Assert.Equal("App", result.Name);
        Assert.Equal(new[] { "define", "compute", "attach:2", "network:Default Switch", "boot" }, provisioner.Calls);

        using (DiscUtils.Vhdx.Disk vhdx = host.OpenVhdx(@"D:\Hyper-V\App\Virtual Hard Disks\App.vhdx"))
        {
            Assert.Equal(TestHost.Pattern(4096, 5), TestHost.ReadAll(vhdx)[..4096]);
        }

        Assert.True(host.FileExists(@"D:\Hyper-V\App\Virtual Hard Disks\App_1.vhdx"));
        Assert.Contains(reports, r => r.Step.StartsWith("Converting disk 2 of 2", StringComparison.Ordinal));
        Assert.Equal(reports.Select(r => r.Percent).Order(), reports.Select(r => r.Percent));
        Assert.True(reports[^1].Percent >= 90);
    }

    /// <summary>
    /// When the virtual machine cannot be made, the importer deletes the converted disks. The source stays.
    /// </summary>
    [Fact]
    public async Task ImportCleansUpAfterFailure()
    {
        using var host = new TestHost();
        WriteVmx(host);
        var provisioner = new RecordingProvisioner { FailAt = "compute" };
        var importer = new ForeignVmImporter(provisioner, host);
        ForeignImportPlan plan = ForeignImportPlan.Create(await importer.LoadAsync(@"D:\src\app.vmx", cancellationToken: TestContext.Current.CancellationToken), new ForeignImportSettings { Name = "App", Location = @"D:\Hyper-V" });

        var error = await Assert.ThrowsAsync<ConversionException>(() => importer.ImportAsync(plan, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("Setting the memory and the processors failed", error.Message);
        Assert.Contains("delete-vm:vm-1", provisioner.Calls);
        Assert.False(host.FileExists(@"D:\Hyper-V\App\Virtual Hard Disks\App.vhdx"));
        Assert.False(host.FileExists(@"D:\Hyper-V\App\Virtual Hard Disks\App_1.vhdx"));
        Assert.True(host.FileExists(@"D:\src\app.vmdk"));
    }

    /// <summary>
    /// The importer does not replace a file that is already at a target path.
    /// </summary>
    [Fact]
    public async Task ImportDoesNotReplaceFiles()
    {
        using var host = new TestHost();
        WriteVmx(host);
        host.WriteText(@"D:\Hyper-V\App\Virtual Hard Disks\App_1.vhdx", "keep");
        var importer = new ForeignVmImporter(new RecordingProvisioner(), host);
        ForeignImportPlan plan = ForeignImportPlan.Create(await importer.LoadAsync(@"D:\src\app.vmx", cancellationToken: TestContext.Current.CancellationToken), new ForeignImportSettings { Name = "App", Location = @"D:\Hyper-V" });

        var error = await Assert.ThrowsAsync<ConversionException>(() => importer.ImportAsync(plan, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("already on the host", error.Message);
        Assert.Equal("keep", File.ReadAllText(host.ToLocal(@"D:\Hyper-V\App\Virtual Hard Disks\App_1.vhdx")));
        Assert.False(host.FileExists(@"D:\Hyper-V\App\Virtual Hard Disks\App.vhdx"));
    }

    /// <summary>
    /// An OVA import checks the manifest, then converts the stream-optimized disks from inside the archive.
    /// </summary>
    [Fact]
    public async Task ImportOvaChecksManifest()
    {
        using var host = new TestHost();
        OvfTests.WriteOva(host, @"D:\ova\app.ova", withManifest: true);
        var importer = new ForeignVmImporter(new RecordingProvisioner(), host);
        ForeignImportPlan plan = ForeignImportPlan.Create(await importer.LoadAsync(@"D:\ova\app.ova", cancellationToken: TestContext.Current.CancellationToken), new ForeignImportSettings { Name = "App", Location = @"D:\Hyper-V" });

        var reports = new List<ConversionProgress>();
        await importer.ImportAsync(plan, new SyncProgress<ConversionProgress>(reports.Add), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains(reports, r => r.Step.Contains("manifest", StringComparison.Ordinal));
        using DiscUtils.Vhdx.Disk vhdx = host.OpenVhdx(@"D:\Hyper-V\App\Virtual Hard Disks\App.vhdx");
        Assert.Equal(Fixtures.StreamOptimizedContent(), TestHost.ReadAll(vhdx));
    }

    /// <summary>
    /// A cancelled import stops and deletes the files that it made.
    /// </summary>
    [Fact]
    public async Task ImportCanBeCancelled()
    {
        using var host = new TestHost();
        WriteVmx(host);
        var importer = new ForeignVmImporter(new RecordingProvisioner(), host);
        ForeignImportPlan plan = ForeignImportPlan.Create(await importer.LoadAsync(@"D:\src\app.vmx", cancellationToken: TestContext.Current.CancellationToken), new ForeignImportSettings { Name = "App", Location = @"D:\Hyper-V" });
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => importer.ImportAsync(plan, null, cancellation.Token));
        Assert.False(host.FileExists(@"D:\Hyper-V\App\Virtual Hard Disks\App.vhdx"));
    }

    /// <summary>
    /// Writes a BIOS virtual machine with two disks and one NAT adapter to "D:\src".
    /// </summary>
    /// <param name="host">The test host.</param>
    private static void WriteVmx(TestHost host)
    {
        host.WriteText(@"D:\src\app.vmx", "displayName = \"App\"\nguestOS = \"windows2019srv-64\"\nmemsize = \"2048\"\nnumvcpus = \"2\"\n"
            + "scsi0.present = \"TRUE\"\nscsi0:0.fileName = \"app.vmdk\"\nscsi0:1.fileName = \"data.vmdk\"\n"
            + "ethernet0.present = \"TRUE\"\nethernet0.connectionType = \"nat\"\n");
        host.MakeVmdk(@"D:\src\app.vmdk", 8L << 20, DiskCreateType.MonolithicSparse, new[] { (0L, TestHost.Pattern(4096, 5)) });
        host.MakeVmdk(@"D:\src\data.vmdk", 4L << 20, DiskCreateType.MonolithicFlat, new[] { (1L << 20, TestHost.Pattern(512, 6)) });
    }

    /// <summary>
    /// Makes a virtual machine with two disks and two adapters, without files.
    /// </summary>
    /// <param name="uefi">True for UEFI firmware.</param>
    /// <param name="family">The guest group.</param>
    /// <returns>The virtual machine.</returns>
    private static ForeignVm SampleVm(bool uefi, GuestOsFamily family)
    {
        var source = new VmdkStreamSource("x.vmdk", () => throw new InvalidOperationException());
        return new ForeignVm
        {
            Name = "app",
            SourcePath = @"D:\src\app.vmx",
            Kind = ForeignSourceKind.Vmx,
            Uefi = uefi,
            SecureBoot = true,
            GuestOsFamily = family,
            MemoryMB = 2048,
            Processors = 2,
            Disks = new[]
            {
                new ForeignDisk("scsi0:0", source, 1L << 30, ForeignBus.Scsi, 0, 0),
                new ForeignDisk("sata0:1", source, 2L << 30, ForeignBus.Sata, 0, 1),
            },
            NetworkAdapters = new[]
            {
                new ForeignNetworkAdapter("ethernet0", "VM Network", "005056000001"),
                new ForeignNetworkAdapter("ethernet1", "Backup", "005056000002"),
            },
        };
    }

    /// <summary>
    /// A provisioner that records the calls and can fail at one step.
    /// </summary>
    private sealed class RecordingProvisioner : VmProvisionerBase
    {
        /// <summary>The recorded calls.</summary>
        public List<string> Calls { get; } = new();

        /// <summary>The call that fails. Null for no failure.</summary>
        public string? FailAt { get; init; }

        /// <inheritdoc />
        public override Task<ProvisioningDefaults> GetDefaultsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProvisioningDefaults(@"D:\Hyper-V", new[] { "Default Switch" }, "Default Switch", new HostPlatform(26100, 4), TpmSupported: true));

        /// <inheritdoc />
        protected override Stream OpenHostFile(string hostPath) => new MemoryStream();

        /// <inheritdoc />
        protected override Task WriteHostFileAsync(string hostPath, byte[] data, CancellationToken cancellationToken) => Record("write");

        /// <inheritdoc />
        protected override Task EnsureHostFolderAsync(string hostPath, CancellationToken cancellationToken) => Record("folder");

        /// <inheritdoc />
        protected override Task DeleteHostFileAsync(string hostPath, CancellationToken cancellationToken) => Record("delete-file");

        /// <inheritdoc />
        protected override async Task<string> DefineSystemAsync(NewVmPlan plan, CancellationToken cancellationToken)
        {
            await Record("define");
            return "vm-1";
        }

        /// <inheritdoc />
        protected override Task SetComputeAsync(string vmId, NewVmPlan plan, CancellationToken cancellationToken) => Record("compute");

        /// <inheritdoc />
        protected override Task AddTpmAsync(string vmId, CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        protected override Task CreateDiskAsync(string path, long sizeBytes, CancellationToken cancellationToken) => Record("disk");

        /// <inheritdoc />
        protected override Task AttachStorageAsync(string vmId, NewVmPlan plan, string? answerIsoPath, CancellationToken cancellationToken) =>
            Record("attach:" + plan.DiskPaths.Count);

        /// <inheritdoc />
        protected override Task ConnectNetworkAsync(string vmId, PlannedNetworkAdapter adapter, CancellationToken cancellationToken) =>
            Record("network:" + (adapter.SwitchName ?? "none"));

        /// <inheritdoc />
        protected override Task SetBootOrderAsync(string vmId, NewVmPlan plan, CancellationToken cancellationToken) => Record("boot");

        /// <inheritdoc />
        protected override Task StartAsync(string vmId, CancellationToken cancellationToken) => Record("start");

        /// <inheritdoc />
        protected override Task TypeTextAsync(string vmId, string text, CancellationToken cancellationToken) => Record("text");

        /// <inheritdoc />
        protected override Task PressKeyAsync(string vmId, ushort virtualKey, CancellationToken cancellationToken) => Record("key");

        /// <inheritdoc />
        protected override Task DeleteSystemAsync(string vmId, CancellationToken cancellationToken) => Record("delete-vm:" + vmId);

        /// <summary>
        /// Records a call, or fails when the call is <see cref="FailAt"/>.
        /// </summary>
        /// <param name="call">The call name.</param>
        /// <returns>A completed task.</returns>
        private Task Record(string call)
        {
            if (call == FailAt)
            {
                throw new InvalidOperationException("Hyper-V refused the change.");
            }

            Calls.Add(call);
            return Task.CompletedTask;
        }
    }
}
