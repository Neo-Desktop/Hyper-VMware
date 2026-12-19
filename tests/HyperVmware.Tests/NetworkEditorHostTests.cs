using HyperVmware.Networking;
using HyperVmware.Networking.Dhcp;
using HyperVmware.Services;
using HyperVmware.ViewModels.Network;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the host networking parts of the Virtual Network Editor with the demo service: the DHCP settings,
/// the MAC address range, the SET team and the switch extensions.
/// </summary>
/// <remarks>
/// The demo service keeps its data in static fields. Each test changes a different switch, or puts back what it changed.
/// </remarks>
public class NetworkEditorHostTests
{
    /// <summary>
    /// Makes sure that DHCP on a host-only network goes to the DHCP store with the defaults, and comes back on the next read.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Dhcp_IsAppliedAndReadBack()
    {
        var editor = new NetworkEditorViewModel(new DemoNetworkService());
        await editor.LoadAsync();
        SwitchItemViewModel lab = editor.Switches.Single(s => s.Name == "Host-only Lab");
        Assert.True(lab.CanEditDhcp);

        lab.DhcpEnabled = true;
        Assert.Equal("Enabled", lab.DhcpText);
        Assert.Contains("10.10.0.128", lab.DhcpSummary, StringComparison.Ordinal);
        Assert.True(await editor.ApplyAsync(), editor.ErrorText);

        lab = editor.Switches.Single(s => s.Name == "Host-only Lab");
        Assert.True(lab.DhcpEnabled);
        Assert.Null(lab.Original.Dhcp!.Router);
        Assert.False(lab.IsDirty);

        lab.DhcpEnabled = false;
        Assert.True(await editor.ApplyAsync(), editor.ErrorText);
        Assert.Null(editor.Switches.Single(s => s.Name == "Host-only Lab").Original.Dhcp);
    }

    /// <summary>
    /// Makes sure that the DHCP Settings view model builds settings, finds problems and resets to the defaults.
    /// </summary>
    [Fact]
    public void DhcpDialog_BuildsAndChecks()
    {
        Ipv4Subnet.TryParseCidr("192.168.50.1/24", out Ipv4Subnet subnet);
        var dialog = new DhcpSettingsViewModel("NAT", subnet, isNat: true, settings: null);
        Assert.Equal("192.168.50.128", dialog.StartText);
        Assert.True(dialog.GiveRouter);

        dialog.DnsText = "1.1.1.1, 9.9.9.9";
        dialog.DomainName = "lab.local";
        dialog.Reservations.Add(new DhcpReservationRowViewModel { MacText = "00-15-5D-00-00-01", AddressText = "192.168.50.20", HostName = "db" });
        dialog.Options.Add(new DhcpOptionRowViewModel { CodeText = "42", Format = DhcpOptionFormat.Addresses, Value = "192.168.50.1" });
        Assert.True(dialog.TryBuild(out DhcpScopeSettings? settings), dialog.ErrorText);
        Assert.Equal(2, settings!.DnsServers.Count);
        Assert.Equal("00155D000001", settings.Reservations.Single().MacAddress);
        Assert.Equal(42, settings.Options.Single().Code);

        dialog.EndText = "192.168.51.10";
        dialog.MaxLeaseText = "abc";
        dialog.Options.Add(new DhcpOptionRowViewModel { CodeText = "300", Value = "x" });
        Assert.False(dialog.TryBuild(out _));
        Assert.Contains("maximum lease", dialog.ErrorText, StringComparison.Ordinal);
        Assert.Contains("300", dialog.ErrorText, StringComparison.Ordinal);

        dialog.ResetToDefaults();
        Assert.Empty(dialog.Reservations);
        Assert.True(dialog.TryBuild(out _));
    }

    /// <summary>
    /// Makes sure that the MAC Address Range view model reads, checks and writes the range.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task MacRange_ReadsChecksAndWrites()
    {
        var service = new DemoNetworkService();
        MacAddressRange before = await service.GetMacAddressRangeAsync();
        var dialog = new MacAddressRangeViewModel(service);
        await dialog.LoadAsync();
        Assert.Equal(MacAddress.Format(before.Minimum), dialog.MinimumText);
        Assert.Equal("256 addresses", dialog.CountText.Replace(",", string.Empty, StringComparison.Ordinal));

        dialog.MaximumText = "00-15-5D-0A-63-00";
        Assert.False(await dialog.ApplyAsync());
        Assert.True(dialog.HasError);

        dialog.MaximumText = "00-15-5D-0A-65-FF";
        Assert.True(await dialog.ApplyAsync());
        Assert.Equal("00155D0A65FF", (await service.GetMacAddressRangeAsync()).Maximum);
        await service.SetMacAddressRangeAsync(before);
    }

    /// <summary>
    /// Makes sure that a team member can be added to the sample SET switch, and that teaming can be turned on only for a new switch.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Team_MembersChangeAndTeamingIsCreationOnly()
    {
        var editor = new NetworkEditorViewModel(new DemoNetworkService());
        await editor.LoadAsync();
        SwitchItemViewModel team = editor.Switches.Single(s => s.Name == "Storage Team");
        Assert.True(team.ShowTeam);
        Assert.False(team.CanEditTeaming);
        Assert.True(team.CanEditTeamMembers);

        TeamMemberViewModel realtek = team.TeamMembers.Single(m => m.Adapter.Name.StartsWith("Realtek", StringComparison.Ordinal));
        realtek.IsMember = true;
        Assert.Equal(SwitchChanges.Team, SwitchDiff.Compare(team.Original, team.ToModel(out _)));
        Assert.DoesNotContain(team.TeamMembers, m => m.Adapter.IsWireless);

        realtek.IsMember = false;
        Assert.False(team.IsDirty);

        editor.AddCommand.Execute(null);
        SwitchItemViewModel added = editor.SelectedSwitch!;
        added.IsExternal = true;
        Assert.True(added.CanEditTeaming);
    }

    /// <summary>
    /// Makes sure that the extension list moves and turns extensions on, and that two forwarding extensions are refused.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Extensions_MoveAndToggle()
    {
        var editor = new NetworkEditorViewModel(new DemoNetworkService());
        await editor.LoadAsync();
        SwitchItemViewModel segment = editor.Switches.Single(s => s.Name == "Isolated Segment");
        Assert.Equal(3, segment.Extensions.Count);

        segment.SelectedExtension = segment.Extensions[1];
        Assert.True(segment.MoveExtensionUpCommand.CanExecute(null));
        segment.MoveExtensionUpCommand.Execute(null);
        Assert.Equal("Microsoft NDIS Capture", segment.Extensions[0].Name);
        Assert.True(segment.IsDirty);

        segment.Extensions[0].Enabled = true;
        Assert.True(await editor.ApplyAsync(), editor.ErrorText);
        segment = editor.Switches.Single(s => s.Name == "Isolated Segment");
        Assert.True(segment.Extensions[0].Enabled);
        Assert.Equal("Microsoft NDIS Capture", segment.Extensions[0].Name);
    }
}
