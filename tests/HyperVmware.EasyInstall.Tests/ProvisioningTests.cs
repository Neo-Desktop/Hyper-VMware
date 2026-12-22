using HyperVmware.EasyInstall.Answers;
using HyperVmware.EasyInstall.GuestOs;
using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.EasyInstall.Tests;

/// <summary>
/// Tests for <see cref="NewVmDraft"/> and <see cref="VmProvisionerBase"/>.
/// </summary>
public class ProvisioningTests
{
    /// <summary>
    /// Checks that a new profile applies its recommended hardware.
    /// </summary>
    [Fact]
    public void ProfileChangeAppliesDefaults()
    {
        var draft = new NewVmDraft { Platform = new HostPlatform(26100, 1) };
        draft.Profile = GuestOsCatalog.Ubuntu;
        Assert.Equal(4096, draft.MemoryMB);
        Assert.Equal(1, draft.Processors);
        Assert.Equal(SecureBootTemplate.MicrosoftUefiCertificateAuthority, draft.SecureBoot);
        Assert.Equal(32, draft.DiskGB);
    }

    /// <summary>
    /// Checks the page validation of the wizard.
    /// </summary>
    [Fact]
    public void PageValidation()
    {
        var draft = new NewVmDraft { Profile = GuestOsCatalog.Ubuntu };
        Assert.NotNull(draft.ValidateInstallSource());
        draft.IsoPath = @"D:\ISO\ubuntu.iso";
        Assert.Null(draft.ValidateInstallSource());

        draft.UserName = "ada";
        draft.Password = "pw";
        draft.ConfirmPassword = "other";
        Assert.Equal("The passwords are not the same.", draft.ValidateEasyInstall());
        draft.ConfirmPassword = "pw";
        Assert.Null(draft.ValidateEasyInstall());

        Assert.NotNull(draft.ValidateName());
        draft.Name = "Ubuntu Dev";
        draft.Location = @"D:\VMs";
        Assert.Null(draft.ValidateName());

        draft.MemoryMB = 1001;
        Assert.NotNull(draft.ValidateHardware());

        // Without Easy Install, the Easy Install page has no errors.
        draft.UseEasyInstall = false;
        draft.Password = string.Empty;
        Assert.Null(draft.ValidateEasyInstall());
    }

    /// <summary>
    /// Checks the plan of an Ubuntu Easy Install.
    /// </summary>
    [Fact]
    public void BuildsEasyInstallPlan()
    {
        NewVmDraft draft = UbuntuDraft();
        NewVmPlan plan = draft.BuildPlan(TestData.Salt);

        Assert.Equal(@"D:\VMs\Ubuntu Dev\Virtual Hard Disks\Ubuntu Dev.vhdx", plan.DiskPath);
        Assert.Equal(@"D:\VMs\Ubuntu Dev\Easy Install\easy-install.iso", plan.AnswerIsoPath);
        Assert.Equal("CIDATA", plan.Answer!.VolumeLabel);
        Assert.Equal(@"D:\ISO\ubuntu.iso", plan.InstallerIsoPath);
        Assert.Equal("Default Switch", plan.SwitchName);
        Assert.Contains("ubuntu-dev", System.Text.Encoding.UTF8.GetString(plan.Answer.Files[1].Content), StringComparison.Ordinal);
        Assert.Empty(plan.Validate());
    }

    /// <summary>
    /// Checks the plan when the user installs the operating system later: no disc, no answer disc, no start.
    /// </summary>
    [Fact]
    public void BuildsInstallLaterPlan()
    {
        NewVmDraft draft = UbuntuDraft();
        draft.Source = InstallSource.Later;
        draft.Generation = 1;
        NewVmPlan plan = draft.BuildPlan();
        Assert.Null(plan.InstallerIsoPath);
        Assert.Null(plan.Answer);
        Assert.False(plan.StartAfterCreate);
        Assert.Equal(SecureBootTemplate.Off, plan.SecureBoot);
    }

    /// <summary>
    /// Checks the largest values for each generation and host version.
    /// </summary>
    /// <param name="generation">The generation.</param>
    /// <param name="build">The Windows build of the host. Zero when it is not known.</param>
    /// <param name="processors">The expected processor limit.</param>
    /// <param name="memoryTB">The expected memory limit in terabytes.</param>
    [Theory]
    [InlineData(1, 26100, 64, 1)]
    [InlineData(2, 26100, 2048, 240)]
    [InlineData(2, 20348, 1024, 240)]
    [InlineData(2, 17763, 240, 12)]
    [InlineData(2, 14393, 240, 12)]
    [InlineData(2, 0, 2048, 240)]
    public void LimitsFollowTheHost(int generation, int build, int processors, long memoryTB)
    {
        VmLimits limits = VmLimits.For(generation, build);
        Assert.Equal(processors, limits.MaxProcessors);
        Assert.Equal(memoryTB * 1024 * 1024, limits.MaxMemoryMB);
    }

    /// <summary>
    /// Checks that the wizard uses the processors of the host, up to the limit of the generation.
    /// </summary>
    [Fact]
    public void WizardProcessorLimit()
    {
        var draft = new NewVmDraft { Platform = new HostPlatform(26100, 512), Generation = 2 };
        Assert.Equal(512, draft.MaxProcessors);
        draft.Processors = 512;
        Assert.Null(draft.ValidateHardware());

        draft.Generation = 1;
        Assert.Equal(64, draft.MaxProcessors);
        Assert.NotNull(draft.ValidateHardware());
    }

    /// <summary>
    /// Checks a plan with an existing disk: no new disk, and the virtual machine can start without an installer disc.
    /// </summary>
    [Fact]
    public void BuildsExistingDiskPlan()
    {
        NewVmDraft draft = UbuntuDraft();
        draft.Source = InstallSource.Later;
        draft.UseExistingDisk = true;
        Assert.NotNull(draft.ValidateDisk());
        draft.ExistingDiskPath = @"D:\Disks\notes.txt";
        Assert.NotNull(draft.ValidateDisk());
        draft.ExistingDiskPath = @" D:\Disks\old server.vhdx ";
        Assert.Null(draft.ValidateDisk());

        NewVmPlan plan = draft.BuildPlan();
        Assert.Equal(new[] { @"D:\Disks\old server.vhdx" }, plan.DiskPaths);
        Assert.True(plan.StartAfterCreate);
        Assert.Empty(plan.Validate());
    }

    /// <summary>
    /// Checks that Easy Install does not run with an existing disk, because the answer file erases the disk.
    /// </summary>
    [Fact]
    public void EasyInstallRefusesExistingDisk()
    {
        NewVmDraft draft = UbuntuDraft();
        draft.UseExistingDisk = true;
        draft.ExistingDiskPath = @"D:\Disks\data.vhdx";
        Assert.Contains("erases", draft.ValidateDisk(), StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => draft.BuildPlan());

        draft.UseEasyInstall = false;
        Assert.Null(draft.ValidateDisk());
    }

    /// <summary>
    /// Checks when a virtual machine gets a TPM: Windows 11 by default, only generation 2, and only when the host supports it.
    /// </summary>
    [Fact]
    public void TpmFollowsProfileGenerationAndHost()
    {
        var draft = new NewVmDraft { Profile = GuestOsCatalog.Windows11 };
        Assert.True(draft.HasVirtualTpm);
        draft.Generation = 1;
        Assert.False(draft.HasVirtualTpm);
        draft.Generation = 2;
        draft.TpmSupported = false;
        Assert.False(draft.HasVirtualTpm);

        draft.TpmSupported = true;
        draft.Profile = GuestOsCatalog.Ubuntu;
        Assert.False(draft.HasVirtualTpm);

        var plan = new NewVmPlan { Name = "a", Location = @"D:\VMs", Generation = 1, VirtualTpm = true };
        Assert.NotEmpty(plan.Validate());
    }

    /// <summary>
    /// Checks that the TPM step runs after the compute step, and that a failure removes the virtual machine.
    /// </summary>
    [Fact]
    public async Task CreateAddsTpm()
    {
        NewVmPlan plan = UbuntuDraft().BuildPlan(TestData.Salt) with { VirtualTpm = true };
        var fake = new FakeProvisioner();
        await fake.CreateAsync(plan);
        Assert.Equal(fake.Calls.IndexOf("compute") + 1, fake.Calls.IndexOf("tpm"));

        var failing = new FakeProvisioner { FailAt = "tpm" };
        await Assert.ThrowsAsync<ProvisioningException>(() => failing.CreateAsync(plan));
        Assert.Contains("delete-vm:vm-1", failing.Calls);
    }

    /// <summary>
    /// Checks the order of the steps, the progress reports and the boot command.
    /// </summary>
    [Fact]
    public async Task CreateRunsAllSteps()
    {
        var fake = new FakeProvisioner();
        var reports = new List<ProvisioningProgress>();
        NewVmPlan plan = UbuntuDraft().BuildPlan(TestData.Salt);

        ProvisioningResult result = await fake.CreateAsync(plan, new SyncProgress(reports.Add));

        Assert.Equal("vm-1", result.VmId);
        Assert.Null(result.Warning);
        Assert.Equal(
            new[] { "write", "define", "compute", "folder", "disk", "attach", "network", "boot", "start" },
            fake.Calls.Where(c => !c.StartsWith("key", StringComparison.Ordinal) && !c.StartsWith("text", StringComparison.Ordinal)).ToArray());
        Assert.Contains("text:linux /casper/vmlinuz autoinstall ---", fake.Calls);
        Assert.Equal(9, reports.Count);
        Assert.Equal(Enumerable.Range(1, 9), reports.Select(r => r.Step));
        Assert.Equal(TimeSpan.FromSeconds(14), fake.Waited);
    }

    /// <summary>
    /// Checks that a failed step removes the virtual machine, the disk and the answer disc.
    /// </summary>
    [Fact]
    public async Task FailureCleansUp()
    {
        var fake = new FakeProvisioner { FailAt = "attach" };
        NewVmPlan plan = UbuntuDraft().BuildPlan(TestData.Salt);

        var error = await Assert.ThrowsAsync<ProvisioningException>(() => fake.CreateAsync(plan));

        Assert.StartsWith("Attaching the disk and the DVD drives failed: attach broke", error.Message, StringComparison.Ordinal);
        Assert.Contains("delete-vm:vm-1", fake.Calls);
        Assert.Contains(@"delete-file:D:\VMs\Ubuntu Dev\Virtual Hard Disks\Ubuntu Dev.vhdx", fake.Calls);
        Assert.Contains(@"delete-file:D:\VMs\Ubuntu Dev\Easy Install\easy-install.iso", fake.Calls);
        Assert.DoesNotContain("start", fake.Calls);
    }

    /// <summary>
    /// Checks that a failed boot command gives a warning and keeps the virtual machine.
    /// </summary>
    [Fact]
    public async Task BootCommandFailureIsWarning()
    {
        var fake = new FakeProvisioner { FailAt = "text" };
        ProvisioningResult result = await fake.CreateAsync(UbuntuDraft().BuildPlan(TestData.Salt));
        Assert.NotNull(result.Warning);
        Assert.DoesNotContain(fake.Calls, c => c.StartsWith("delete", StringComparison.Ordinal));
    }

    /// <summary>
    /// Checks that a plan with existing disks does not make a disk, and that each network adapter gets a step.
    /// A failure does not delete the existing disks, because the caller owns them.
    /// </summary>
    [Fact]
    public async Task ExistingDisksAndAdapters()
    {
        var plan = new NewVmPlan
        {
            Name = "Imported",
            Location = @"D:\VMs",
            StartAfterCreate = false,
            ExistingDisks = new[] { @"D:\VMs\Imported\a.vhdx", @"D:\VMs\Imported\b.vhdx" },
            NetworkAdapters = new[] { new PlannedNetworkAdapter("LAN", "005056AABBCC"), new PlannedNetworkAdapter(null, null, "Spare") },
        };
        var reports = new List<ProvisioningProgress>();
        var fake = new FakeProvisioner();

        await fake.CreateAsync(plan, new SyncProgress(reports.Add));

        Assert.Equal(new[] { "define", "compute", "attach", "network", "network", "boot" }, fake.Calls);
        Assert.Contains(reports, r => r.Text == "Attaching the disks and the DVD drives");
        Assert.Contains(reports, r => r.Text == "Adding \"Spare\" (not connected)");
        Assert.Equal(plan.ExistingDisks, plan.DiskPaths);

        var failing = new FakeProvisioner { FailAt = "boot" };
        await Assert.ThrowsAsync<ProvisioningException>(() => failing.CreateAsync(plan));
        Assert.DoesNotContain(failing.Calls, c => c.StartsWith("delete-file", StringComparison.Ordinal));
    }

    /// <summary>
    /// Checks the rules for existing disks, the number of adapters and static MAC addresses.
    /// </summary>
    [Fact]
    public void PlanChecksImportValues()
    {
        var plan = new NewVmPlan { Name = "a", Location = @"D:\VMs", DiskGB = 0, ExistingDisks = new[] { @"D:\a.vhdx" } };
        Assert.Empty(plan.Validate());
        Assert.NotEmpty((plan with { ExistingDisks = new[] { "a.vhdx" } }).Validate());
        Assert.NotEmpty((plan with { NetworkAdapters = Enumerable.Repeat(new PlannedNetworkAdapter("x"), 9).ToArray() }).Validate());
        Assert.NotEmpty((plan with { NetworkAdapters = new[] { new PlannedNetworkAdapter("x", "010203040506") } }).Validate());
        Assert.Equal("Default", Assert.Single(new NewVmPlan { Name = "a", Location = @"D:\VMs", SwitchName = "Default" }.EffectiveNetworkAdapters).SwitchName);
    }

    /// <summary>
    /// Checks the MAC address rules: 12 digits, no multicast bit, and the usual separators.
    /// </summary>
    /// <param name="input">The address text.</param>
    /// <param name="expected">The normalized address, or null when it is not valid.</param>
    [Theory]
    [InlineData("00:50:56:a1:b2:c3", "005056A1B2C3")]
    [InlineData("00-0C-29-01-02-03", "000C29010203")]
    [InlineData("01:00:5e:00:00:01", null)]
    [InlineData("00:00:00:00:00:00", null)]
    [InlineData("0050", null)]
    [InlineData("", null)]
    public void NormalizeMac(string input, string? expected) => Assert.Equal(expected, PlannedNetworkAdapter.NormalizeMac(input));

    /// <summary>
    /// Checks that a plan with errors stops before the first step.
    /// </summary>
    [Fact]
    public async Task InvalidPlanStops()
    {
        var fake = new FakeProvisioner();
        var plan = new NewVmPlan { Name = "a", Location = "relative" };
        await Assert.ThrowsAsync<ProvisioningException>(() => fake.CreateAsync(plan));
        Assert.Empty(fake.Calls);
    }

    /// <summary>
    /// Makes a valid Ubuntu Easy Install draft.
    /// </summary>
    /// <returns>The draft.</returns>
    private static NewVmDraft UbuntuDraft() => new()
    {
        Profile = GuestOsCatalog.Ubuntu,
        IsoPath = @"D:\ISO\ubuntu.iso",
        FullName = "Ada Lovelace",
        UserName = "ada",
        Password = "pw",
        ConfirmPassword = "pw",
        Name = "Ubuntu Dev",
        Location = @"D:\VMs",
        SwitchName = "Default Switch",
        Locale = TestData.Locale,
    };

    /// <summary>
    /// An <see cref="IProgress{T}"/> that reports on the calling thread, so that the test sees all reports at once.
    /// </summary>
    /// <param name="action">The action for each report.</param>
    private sealed class SyncProgress(Action<ProvisioningProgress> action) : IProgress<ProvisioningProgress>
    {
        /// <inheritdoc />
        public void Report(ProvisioningProgress value) => action(value);
    }

    /// <summary>
    /// A provisioner that records the calls and can fail at one step.
    /// </summary>
    private sealed class FakeProvisioner : VmProvisionerBase
    {
        /// <summary>The recorded calls.</summary>
        public List<string> Calls { get; } = new();

        /// <summary>The call that throws an exception. Null for no failure.</summary>
        public string? FailAt { get; init; }

        /// <summary>The total time of the waits.</summary>
        public TimeSpan Waited { get; private set; }

        /// <inheritdoc />
        public override Task<ProvisioningDefaults> GetDefaultsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProvisioningDefaults(@"D:\VMs", new[] { "Default Switch" }, "Default Switch", new HostPlatform(26100, 4), TpmSupported: true));

        /// <inheritdoc />
        protected override Stream OpenHostFile(string hostPath) => new MemoryStream();

        /// <inheritdoc />
        protected override Task WriteHostFileAsync(string hostPath, byte[] data, CancellationToken cancellationToken) => Record("write");

        /// <inheritdoc />
        protected override Task EnsureHostFolderAsync(string hostPath, CancellationToken cancellationToken) => Record("folder");

        /// <inheritdoc />
        protected override Task DeleteHostFileAsync(string hostPath, CancellationToken cancellationToken) => Record("delete-file:" + hostPath);

        /// <inheritdoc />
        protected override async Task<string> DefineSystemAsync(NewVmPlan plan, CancellationToken cancellationToken)
        {
            await Record("define");
            return "vm-1";
        }

        /// <inheritdoc />
        protected override Task SetComputeAsync(string vmId, NewVmPlan plan, CancellationToken cancellationToken) => Record("compute");

        /// <inheritdoc />
        protected override Task AddTpmAsync(string vmId, CancellationToken cancellationToken) => Record("tpm");

        /// <inheritdoc />
        protected override Task CreateDiskAsync(string path, long sizeBytes, CancellationToken cancellationToken) => Record("disk");

        /// <inheritdoc />
        protected override Task AttachStorageAsync(string vmId, NewVmPlan plan, string? answerIsoPath, CancellationToken cancellationToken) => Record("attach");

        /// <inheritdoc />
        protected override Task ConnectNetworkAsync(string vmId, PlannedNetworkAdapter adapter, CancellationToken cancellationToken) => Record("network");

        /// <inheritdoc />
        protected override Task SetBootOrderAsync(string vmId, NewVmPlan plan, CancellationToken cancellationToken) => Record("boot");

        /// <inheritdoc />
        protected override Task StartAsync(string vmId, CancellationToken cancellationToken) => Record("start");

        /// <inheritdoc />
        protected override Task TypeTextAsync(string vmId, string text, CancellationToken cancellationToken) =>
            FailAt == "text" ? throw new InvalidOperationException("no keyboard") : Record("text:" + text);

        /// <inheritdoc />
        protected override Task PressKeyAsync(string vmId, ushort virtualKey, CancellationToken cancellationToken) => Record("key:" + virtualKey);

        /// <inheritdoc />
        protected override Task DeleteSystemAsync(string vmId, CancellationToken cancellationToken) => Record("delete-vm:" + vmId);

        /// <inheritdoc />
        protected override Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
        {
            Waited += delay;
            return Task.CompletedTask;
        }

        /// <summary>
        /// Records a call, or throws when the call is <see cref="FailAt"/>.
        /// </summary>
        /// <param name="call">The call name.</param>
        /// <returns>A completed task.</returns>
        private Task Record(string call)
        {
            if (call == FailAt)
            {
                throw new InvalidOperationException(call + " broke");
            }

            Calls.Add(call);
            return Task.CompletedTask;
        }
    }
}
