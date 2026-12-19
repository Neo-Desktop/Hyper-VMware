using HyperVmware.Networking;
using HyperVmware.Networking.Dhcp;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the host networking rules: the MAC address range, the switch extensions, Switch Embedded Teaming
/// and the DHCP settings of a switch.
/// </summary>
public class HostNetworkingTests
{
    private static readonly VirtualSwitch Team = new()
    {
        Id = "2F1A6C3E-1B7D-4E8A-9C11-5D2E7F0A1B05",
        Name = "Team",
        Type = SwitchType.External,
        ExternalAdapterId = "A",
        EmbeddedTeaming = true,
        TeamAdapterIds = ["B"],
        AllowManagementOS = true,
    };

    private static readonly VirtualSwitch Nat = new()
    {
        Id = "2F1A6C3E-1B7D-4E8A-9C11-5D2E7F0A1B02",
        Name = "NAT",
        Type = SwitchType.Nat,
        Subnet = Subnet("192.168.100.1/24"),
        NatName = "NAT",
    };

    private static readonly SwitchExtension Wfp = new("WFP", "Microsoft Windows Filtering Platform", "Microsoft", "10.0", SwitchExtensionKind.Filter, true);
    private static readonly SwitchExtension Capture = new("CAP", "Microsoft NDIS Capture", "Microsoft", "10.0", SwitchExtensionKind.Capture, false);
    private static readonly SwitchExtension Vfp = new("VFP", "Forwarding A", "Contoso", "1.0", SwitchExtensionKind.Forwarding, true);
    private static readonly SwitchExtension Other = new("OTH", "Forwarding B", "Fabrikam", "1.0", SwitchExtensionKind.Forwarding, false);

    /// <summary>
    /// Makes sure that the default range is the Hyper-V default and that the range checks work.
    /// </summary>
    [Fact]
    public void MacRange_DefaultAndChecks()
    {
        Ipv4Subnet.TryParseAddress("10.1.10.100", out uint host);
        MacAddressRange range = MacAddressRange.DefaultFor(host);
        Assert.Equal("00155D0A6400", range.Minimum);
        Assert.Equal("00155D0A64FF", range.Maximum);
        Assert.Equal(256, range.Count);
        Assert.Empty(range.Validate());

        MacAddressRange typed = MacAddressRange.FromText("00-15-5d-0a-64-00", "00:15:5D:0A:65:FF");
        Assert.Equal(512, typed.Count);
        Assert.Empty(typed.Validate());

        Assert.Contains(MacAddressRange.FromText("01155D000000", "01155D0000FF").Validate(), e => e.Contains("unicast", StringComparison.Ordinal));
        Assert.Contains(MacAddressRange.FromText("00155D0000FF", "00155D000000").Validate(), e => e.Contains("lower", StringComparison.Ordinal));
        Assert.Contains(MacAddressRange.FromText("00155D000000", "00155E0000FF").Validate(), e => e.Contains("prefix", StringComparison.Ordinal));
        Assert.Equal(0, MacAddressRange.FromText("x", "y").Count);
    }

    /// <summary>
    /// Makes sure that two forwarding extensions cannot be on together, and that a state or order change is a change.
    /// </summary>
    [Fact]
    public void Extensions_RulesAndChanges()
    {
        VirtualSwitch original = Nat with { Extensions = [Wfp, Capture, Vfp, Other] };
        Assert.Empty(SwitchValidator.Validate(original, []));

        VirtualSwitch twoForwarding = original with { Extensions = [Wfp, Capture, Vfp, Other with { Enabled = true }] };
        Assert.Contains(SwitchValidator.Validate(twoForwarding, []), e => e.Contains("one forwarding", StringComparison.Ordinal));
        Assert.Equal(SwitchChanges.Extensions, SwitchDiff.Compare(original, twoForwarding));

        VirtualSwitch reordered = original with { Extensions = [Capture, Wfp, Vfp, Other] };
        Assert.Equal(SwitchChanges.Extensions, SwitchDiff.Compare(original, reordered));
        Assert.False(SwitchExtensionRules.SameOrder(original.Extensions, reordered.Extensions));
        Assert.Equal(SwitchChanges.None, SwitchDiff.Compare(original, original with { Extensions = original.Extensions.ToList() }));

        IReadOnlyList<SwitchExtension> changed = SwitchExtensionRules.StateChanges(original.Extensions, [Wfp with { Enabled = false }, Capture, Vfp, Other]);
        Assert.Equal("WFP", Assert.Single(changed).Id);
    }

    /// <summary>
    /// Makes sure that a team member or load balancing change is a team change, not a port change, and that
    /// turning teaming on or off for an existing switch is a creation-only change.
    /// </summary>
    [Fact]
    public void Team_Changes()
    {
        Assert.Equal(["A", "B"], Team.AllAdapterIds());
        Assert.Equal(SwitchChanges.Team, SwitchDiff.Compare(Team, Team with { TeamAdapterIds = ["B", "C"] }));
        Assert.Equal(SwitchChanges.Team, SwitchDiff.Compare(Team, Team with { ExternalAdapterId = "C" }));
        Assert.Equal(SwitchChanges.None, SwitchDiff.Compare(Team, Team with { ExternalAdapterId = "B", TeamAdapterIds = ["A"] }));
        Assert.Equal(SwitchChanges.Team, SwitchDiff.Compare(Team, Team with { LoadBalancing = TeamLoadBalancing.HyperVPort }));
        Assert.True(SwitchDiff.Compare(Team, Team with { EmbeddedTeaming = false, TeamAdapterIds = [] }).HasFlag(SwitchChanges.CreationOnly));
    }

    /// <summary>
    /// Makes sure that the team checks find too many members, duplicates, a team on the wrong type and a shared adapter.
    /// </summary>
    [Fact]
    public void Team_Validation()
    {
        Assert.Empty(SwitchValidator.Validate(Team, []));
        Assert.Contains(SwitchValidator.Validate(Team with { TeamAdapterIds = ["B", "C", "D", "E", "F", "G", "H", "I"] }, []), e => e.Contains("at most 8", StringComparison.Ordinal));
        Assert.Contains(SwitchValidator.Validate(Team with { TeamAdapterIds = ["a"] }, []), e => e.Contains("two times", StringComparison.Ordinal));
        Assert.Contains(SwitchValidator.Validate(Nat with { EmbeddedTeaming = true }, []), e => e.Contains("Switch Embedded Teaming", StringComparison.Ordinal));

        VirtualSwitch single = new() { Name = "LAN", Type = SwitchType.External, ExternalAdapterId = "B" };
        Assert.Contains(SwitchValidator.Validate(single, [Team]), e => e.Contains("same physical adapter", StringComparison.Ordinal));
    }

    /// <summary>
    /// Makes sure that DHCP is allowed only for NAT and host-only switches with an address, and that a DHCP change,
    /// an address change and a rename of a DHCP switch are DHCP changes.
    /// </summary>
    [Fact]
    public void Dhcp_RulesAndChanges()
    {
        DhcpScopeSettings dhcp = DhcpScopeSettings.DefaultFor(Nat.Subnet!.Value, isNat: true);
        VirtualSwitch withDhcp = Nat with { Dhcp = dhcp };
        Assert.Empty(SwitchValidator.Validate(withDhcp, []));
        Assert.Equal(SwitchChanges.Dhcp, SwitchDiff.Compare(Nat, withDhcp));
        Assert.Equal(SwitchChanges.None, SwitchDiff.Compare(withDhcp, withDhcp with { Dhcp = dhcp with { } }));
        Assert.Equal(SwitchChanges.Name | SwitchChanges.Dhcp, SwitchDiff.Compare(withDhcp, withDhcp with { Name = "NAT 2" }));
        Assert.True(SwitchDiff.Compare(withDhcp, withDhcp with { Subnet = Subnet("192.168.100.2/24") }).HasFlag(SwitchChanges.Dhcp));

        Assert.Contains(SwitchValidator.Validate(withDhcp with { Type = SwitchType.Private, AllowManagementOS = false }, []), e => e.Contains("only NAT and host-only", StringComparison.Ordinal));
        Assert.Contains(SwitchValidator.Validate(withDhcp with { Type = SwitchType.Internal, Subnet = null }, []), e => e.Contains("needs a host IP", StringComparison.Ordinal));
        Assert.Contains(SwitchValidator.Validate(withDhcp with { Dhcp = dhcp with { RangeEnd = dhcp.RangeStart - 1 } }, []), e => e.Contains("after", StringComparison.Ordinal));
    }

    /// <summary>
    /// Parses CIDR text for the test data.
    /// </summary>
    /// <param name="cidr">The text.</param>
    /// <returns>The subnet.</returns>
    private static Ipv4Subnet Subnet(string cidr) => Ipv4Subnet.TryParseCidr(cidr, out Ipv4Subnet value) ? value : throw new ArgumentException(cidr);
}
