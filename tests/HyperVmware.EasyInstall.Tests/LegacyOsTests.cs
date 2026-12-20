using HyperVmware.EasyInstall.GuestOs;
using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.EasyInstall.Tests;

/// <summary>
/// Tests for the profiles of operating systems that are older than Windows Vista, such as Windows NT 4.0.
/// They need generation 1, one processor, static memory, a legacy network adapter and, for some, the processor compatibility.
/// </summary>
public class LegacyOsTests
{
    /// <summary>The identifiers of the profiles that need the processor compatibility for older operating systems.</summary>
    private static readonly string[] CompatibilityIds = { "windows-nt4", "windows-9x", "ms-dos" };

    /// <summary>
    /// Gives the identifiers of all the legacy profiles.
    /// </summary>
    /// <returns>One row for each profile.</returns>
    public static IEnumerable<object[]> LegacyIds() =>
        new[] { "windows-xp", "windows-2000", "windows-nt4", "windows-9x", "ms-dos" }.Select(id => new object[] { id });

    /// <summary>
    /// Checks that a legacy profile sets the safe hardware in the wizard.
    /// </summary>
    /// <param name="id">The profile identifier.</param>
    [Theory]
    [MemberData(nameof(LegacyIds))]
    public void ProfileSetsSafeHardware(string id)
    {
        GuestOsProfile profile = GuestOsCatalog.Find(id)!;
        var draft = new NewVmDraft { DynamicMemory = true };
        draft.Profile = profile;

        Assert.True(profile.IsLegacy);
        Assert.False(profile.SupportsEasyInstall);
        Assert.Equal(1, draft.Generation);
        Assert.Equal(1, draft.Processors);
        Assert.False(draft.DynamicMemory);
        Assert.InRange(draft.MemoryMB, 32, 512);
        Assert.Equal(SecureBootTemplate.Off, draft.SecureBoot);
        Assert.True(draft.LegacyNetworkAdapter);
        Assert.Equal(CompatibilityIds.Contains(id), draft.CompatibilityForOlderOperatingSystems);
        Assert.True(HostPath.IsValidName(profile.DisplayName), "The display name is the first virtual machine name.");
    }

    /// <summary>
    /// Checks that a modern profile turns off the legacy settings again.
    /// </summary>
    [Fact]
    public void ModernProfileClearsLegacySettings()
    {
        var draft = new NewVmDraft { Profile = GuestOsCatalog.WindowsNt4 };
        draft.Profile = GuestOsCatalog.Windows11;

        Assert.False(draft.LegacyNetworkAdapter);
        Assert.False(draft.CompatibilityForOlderOperatingSystems);
        Assert.Equal(2, draft.Generation);
    }

    /// <summary>
    /// Checks that the Windows NT 4.0 plan has the processor compatibility and one legacy adapter on the switch.
    /// </summary>
    [Fact]
    public void Nt4PlanHasCompatibilityAndLegacyAdapter()
    {
        NewVmPlan plan = Nt4Draft().BuildPlan();

        Assert.True(plan.CompatibilityForOlderOperatingSystems);
        Assert.True(plan.LegacyNetworkAdapter);
        Assert.Equal(1, plan.Generation);
        Assert.Equal(2, plan.DiskGB);
        Assert.Equal(64, plan.MemoryMB);
        PlannedNetworkAdapter adapter = Assert.Single(plan.EffectiveNetworkAdapters);
        Assert.True(adapter.Legacy);
        Assert.Equal("Default Switch", adapter.SwitchName);
        Assert.Equal(PlannedNetworkAdapter.LegacyName, adapter.Name);
        Assert.Empty(plan.Validate());
    }

    /// <summary>
    /// Checks that the wizard refuses generation 2 and dynamic memory for a legacy profile.
    /// </summary>
    [Fact]
    public void HardwarePageRefusesGeneration2AndDynamicMemory()
    {
        NewVmDraft draft = Nt4Draft();
        Assert.Null(draft.ValidateHardware());

        draft.Generation = 2;
        Assert.Contains("generation 1", draft.ValidateHardware(), StringComparison.Ordinal);

        draft.Generation = 1;
        draft.DynamicMemory = true;
        Assert.Contains("dynamic memory", draft.ValidateHardware(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Checks that a plan refuses a legacy adapter on generation 2 and more than four legacy adapters.
    /// </summary>
    [Fact]
    public void PlanChecksLegacyAdapters()
    {
        var gen2 = new NewVmPlan { Name = "VM", Location = @"D:\VMs", Generation = 2, SwitchName = "LAN", LegacyNetworkAdapter = true };
        Assert.Contains(gen2.Validate(), e => e.Contains("generation 1", StringComparison.Ordinal));

        var many = new NewVmPlan
        {
            Name = "VM",
            Location = @"D:\VMs",
            Generation = 1,
            NetworkAdapters = Enumerable.Range(0, PlannedNetworkAdapter.MaxLegacyCount + 1).Select(_ => new PlannedNetworkAdapter("LAN", Legacy: true)).ToList(),
        };
        Assert.Contains(many.Validate(), e => e.Contains("legacy network adapters", StringComparison.Ordinal));
    }

    /// <summary>
    /// Checks that the user can turn on the processor compatibility for a profile that does not need it.
    /// </summary>
    [Fact]
    public void UserCanTurnOnCompatibility()
    {
        NewVmDraft draft = Nt4Draft();
        draft.Profile = GuestOsCatalog.Other;
        draft.Generation = 1;
        draft.CompatibilityForOlderOperatingSystems = true;
        draft.LegacyNetworkAdapter = true;

        NewVmPlan plan = draft.BuildPlan();
        Assert.True(plan.CompatibilityForOlderOperatingSystems);
        Assert.True(Assert.Single(plan.EffectiveNetworkAdapters).Legacy);
    }

    /// <summary>
    /// Makes a draft for Windows NT 4.0 from an installer disc, with all pages filled.
    /// </summary>
    /// <returns>The draft.</returns>
    private static NewVmDraft Nt4Draft() => new()
    {
        Profile = GuestOsCatalog.WindowsNt4,
        IsoPath = @"D:\ISO\nt4.iso",
        Name = "Windows NT 4.0",
        Location = @"D:\VMs",
        SwitchName = "Default Switch",
    };
}
