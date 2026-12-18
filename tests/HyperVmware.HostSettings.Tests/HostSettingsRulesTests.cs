using HyperVmware.Models;
using Xunit;

namespace HyperVmware.HostSettings.Tests;

/// <summary>
/// Tests for <see cref="MigrationNetwork"/> and <see cref="HostSettingsRules"/>.
/// </summary>
public sealed class HostSettingsRulesTests
{
    /// <summary>
    /// A network text keeps only the network part of the address. One address gets the full prefix length.
    /// </summary>
    /// <param name="text">The text that the user typed.</param>
    /// <param name="expected">The network as text.</param>
    [Theory]
    [InlineData("10.0.10.0/24", "10.0.10.0/24")]
    [InlineData(" 10.0.10.77/24 ", "10.0.10.0/24")]
    [InlineData("192.168.1.5", "192.168.1.5/32")]
    [InlineData("172.16.200.1/12", "172.16.0.0/12")]
    [InlineData("fd00::1/64", "fd00::/64")]
    [InlineData("0.0.0.0/0", "0.0.0.0/0")]
    public void Network_ParsesSubnet(string text, string expected)
    {
        Assert.True(MigrationNetwork.TryParse(text, out MigrationNetwork? network));
        Assert.Equal(expected, network!.ToString());
    }

    /// <summary>
    /// A text that is not an address, or a prefix length out of range, is not a network.
    /// </summary>
    /// <param name="text">The text that the user typed.</param>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("server01")]
    [InlineData("10.0.0.0/33")]
    [InlineData("10.0.0.0/-1")]
    [InlineData("10.0.0.0/x")]
    [InlineData("fd00::/129")]
    public void Network_RejectsWrongText(string text)
    {
        Assert.False(MigrationNetwork.TryParse(text, out MigrationNetwork? network));
        Assert.Null(network);
    }

    /// <summary>
    /// Correct settings give no problem. Each wrong value gives its own problem.
    /// </summary>
    [Fact]
    public void Validate_FindsEachProblem()
    {
        Assert.Empty(HostSettingsRules.Validate(Sample()));

        HostHyperVSettings wrong = Sample() with
        {
            VirtualHardDiskPath = "disks",
            VirtualMachinePath = " ",
            MaximumStorageMigrations = 0,
            LiveMigration = Sample().LiveMigration with { Enabled = true, UseAnyNetwork = false, MaximumMigrations = 1000, Networks = Array.Empty<MigrationNetwork>() },
        };
        IReadOnlyList<string> problems = HostSettingsRules.Validate(wrong);

        Assert.Equal(5, problems.Count);
        Assert.Contains(problems, p => p.Contains("full path", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("Type the folder for virtual machines", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("storage migrations", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("live migrations", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("at least one network", StringComparison.Ordinal));
    }

    /// <summary>
    /// A list of networks must not have the same network two times. With live migration off, an empty list is correct.
    /// </summary>
    [Fact]
    public void ValidateLiveMigration_ChecksNetworks()
    {
        var net = new MigrationNetwork("10.0.10.0", 24);
        LiveMigrationSettings duplicate = LiveMigrationSettings.Default with { Enabled = true, UseAnyNetwork = false, Networks = new[] { net, net } };
        LiveMigrationSettings offEmpty = LiveMigrationSettings.Default with { UseAnyNetwork = false };

        Assert.Single(HostSettingsRules.ValidateLiveMigration(duplicate), p => p.Contains("two times", StringComparison.Ordinal));
        Assert.Empty(HostSettingsRules.ValidateLiveMigration(offEmpty));
    }

    /// <summary>
    /// The compare finds the groups that changed. Paths ignore case and trailing separators.
    /// A change of NUMA spanning also tells that the management service must restart.
    /// </summary>
    [Fact]
    public void Compare_FindsChangedGroups()
    {
        HostHyperVSettings a = Sample();

        Assert.Equal(HostSettingsChange.None, HostSettingsRules.Compare(a, a with { VirtualHardDiskPath = @"d:\HYPER-V\Disks\" }));
        Assert.Equal(HostSettingsChange.None, HostSettingsRules.Compare(a, a with { LiveMigration = a.LiveMigration with { Networks = a.LiveMigration.Networks.ToList() } }));
        Assert.Equal(HostSettingsChange.ManagementService, HostSettingsRules.Compare(a, a with { EnhancedSessionModeEnabled = false }));
        Assert.Equal(
            HostSettingsChange.ManagementService | HostSettingsChange.NumaSpanning,
            HostSettingsRules.Compare(a, a with { NumaSpanningEnabled = false }));
        Assert.Equal(HostSettingsChange.MigrationService, HostSettingsRules.Compare(a, a with { MaximumStorageMigrations = 4 }));
        Assert.Equal(
            HostSettingsChange.MigrationService,
            HostSettingsRules.Compare(a, a with { LiveMigration = a.LiveMigration with { Authentication = MigrationAuthentication.Kerberos } }));
        Assert.Equal(
            HostSettingsChange.MigrationNetworks,
            HostSettingsRules.Compare(a, a with { LiveMigration = a.LiveMigration with { UseAnyNetwork = true } }));
    }

    /// <summary>
    /// With "use any network" on before and after, a change of the stored list is not a change, because Hyper-V does not use the list.
    /// </summary>
    [Fact]
    public void Compare_IgnoresListWhenAnyNetwork()
    {
        HostHyperVSettings a = Sample() with { LiveMigration = Sample().LiveMigration with { UseAnyNetwork = true } };
        HostHyperVSettings b = a with { LiveMigration = a.LiveMigration with { Networks = Array.Empty<MigrationNetwork>() } };

        Assert.Equal(HostSettingsChange.None, HostSettingsRules.Compare(a, b));
    }

    /// <summary>
    /// The network plan adds only the new networks and removes only the networks that are not in the new list.
    /// </summary>
    [Fact]
    public void PlanNetworks_AddsAndRemovesOnlyDifferences()
    {
        var a = new MigrationNetwork("10.0.1.0", 24);
        var b = new MigrationNetwork("10.0.2.0", 24);
        var c = new MigrationNetwork("10.0.3.0", 24);

        (IReadOnlyList<MigrationNetwork> add, IReadOnlyList<MigrationNetwork> remove) =
            HostSettingsRules.PlanNetworks(new[] { a, b }, new[] { b, c, c });

        Assert.Equal(new[] { c }, add);
        Assert.Equal(new[] { a }, remove);
    }

    /// <summary>
    /// Turning on live migration for a host without networks also selects "use any network", so that the settings are correct.
    /// A host with networks keeps them.
    /// </summary>
    [Fact]
    public void WithLiveMigrationEnabled_GivesCorrectSettings()
    {
        HostHyperVSettings noNetworks = Sample() with
        {
            LiveMigration = LiveMigrationSettings.Default with { UseAnyNetwork = false },
        };
        HostHyperVSettings withNetworks = Sample() with { LiveMigration = Sample().LiveMigration with { Enabled = false } };

        HostHyperVSettings a = HostSettingsRules.WithLiveMigrationEnabled(noNetworks);
        HostHyperVSettings b = HostSettingsRules.WithLiveMigrationEnabled(withNetworks);

        Assert.True(a.LiveMigration is { Enabled: true, UseAnyNetwork: true });
        Assert.Empty(HostSettingsRules.Validate(a));
        Assert.True(b.LiveMigration is { Enabled: true, UseAnyNetwork: false });
        Assert.Single(b.LiveMigration.Networks);
    }

    /// <summary>
    /// The texts for the user name the hosts and the change.
    /// </summary>
    [Fact]
    public void Texts_NameHostsAndChanges()
    {
        Assert.Equal(string.Empty, HostSettingsRules.LiveMigrationOffText(Array.Empty<string>()));
        Assert.StartsWith("Live migration is off on HV02.", HostSettingsRules.LiveMigrationOffText(new[] { "HV02" }), StringComparison.Ordinal);
        Assert.StartsWith("Live migration is off on HV01 and HV02.", HostSettingsRules.LiveMigrationOffText(new[] { "HV01", "HV02" }), StringComparison.Ordinal);
        Assert.Equal("Off", HostSettingsRules.LiveMigrationSummary(LiveMigrationSettings.Default));
        Assert.Equal("On, 2 at a time", HostSettingsRules.LiveMigrationSummary(Sample().LiveMigration));
        Assert.Null(HostSettingsRules.AfterApplyText(HostSettingsChange.ManagementService));
        Assert.Contains("Restart", HostSettingsRules.AfterApplyText(HostSettingsChange.NumaSpanning), StringComparison.Ordinal);
    }

    /// <summary>
    /// Gives correct sample settings: live migration on, with one network.
    /// </summary>
    /// <returns>The settings.</returns>
    internal static HostHyperVSettings Sample() => new(
        @"D:\Hyper-V\Disks",
        @"D:\Hyper-V",
        NumaSpanningEnabled: true,
        EnhancedSessionModeEnabled: true,
        new LiveMigrationSettings(true, MigrationAuthentication.CredSsp, 2, false, new[] { new MigrationNetwork("10.0.10.0", 24) }, MigrationPerformance.Compression),
        MaximumStorageMigrations: 2);
}
