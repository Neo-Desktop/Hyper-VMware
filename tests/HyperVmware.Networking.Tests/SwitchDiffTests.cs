using HyperVmware.Networking;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for <see cref="SwitchDiff"/>.
/// </summary>
public class SwitchDiffTests
{
    private static readonly VirtualSwitch Nat = new()
    {
        Id = "2F1A6C3E-1B7D-4E8A-9C11-5D2E7F0A1B02",
        Name = "NAT",
        Type = SwitchType.Nat,
        Subnet = Subnet("192.168.100.1/24"),
        NatName = "NAT",
        PortForwards = new[] { new PortForward(ForwardProtocol.Tcp, 2222, "192.168.100.10", 22) },
    };

    /// <summary>
    /// Makes sure that two equal configurations give no change.
    /// </summary>
    [Fact]
    public void SameSwitch_HasNoChanges()
    {
        VirtualSwitch copy = Nat with { PortForwards = Nat.PortForwards.ToList() };
        Assert.Equal(SwitchChanges.None, SwitchDiff.Compare(Nat, copy));
    }

    /// <summary>
    /// Makes sure that a different rule order or description is not a change.
    /// </summary>
    [Fact]
    public void RuleOrderAndDescription_AreNotChanges()
    {
        VirtualSwitch two = Nat with
        {
            PortForwards = new[]
            {
                new PortForward(ForwardProtocol.Udp, 53, "192.168.100.2", 53),
                new PortForward(ForwardProtocol.Tcp, 2222, "192.168.100.10", 22),
            },
        };
        VirtualSwitch reordered = two with
        {
            PortForwards = new[]
            {
                new PortForward(ForwardProtocol.Tcp, 2222, "192.168.100.10", 22, "SSH"),
                new PortForward(ForwardProtocol.Udp, 53, "192.168.100.2", 53),
            },
        };

        Assert.Equal(SwitchChanges.None, SwitchDiff.Compare(two, reordered));
    }

    /// <summary>
    /// Makes sure that a new rule changes only the rules.
    /// </summary>
    [Fact]
    public void NewRule_ChangesOnlyRules()
    {
        VirtualSwitch updated = Nat with
        {
            PortForwards = Nat.PortForwards.Append(new PortForward(ForwardProtocol.Tcp, 8080, "192.168.100.20", 80)).ToList(),
        };

        Assert.Equal(SwitchChanges.PortForwards, SwitchDiff.Compare(Nat, updated));
    }

    /// <summary>
    /// Makes sure that a new NAT subnet makes the NAT object, the address and the rules again.
    /// </summary>
    [Fact]
    public void NewNatSubnet_RecreatesNat()
    {
        VirtualSwitch updated = Nat with { Subnet = Subnet("10.50.0.1/24") };

        Assert.Equal(
            SwitchChanges.HostAddress | SwitchChanges.Nat | SwitchChanges.PortForwards,
            SwitchDiff.Compare(Nat, updated));
    }

    /// <summary>
    /// Makes sure that a change from NAT to private removes the host side.
    /// </summary>
    [Fact]
    public void NatToPrivate_ChangesPortsAddressAndNat()
    {
        VirtualSwitch updated = Nat with { Type = SwitchType.Private };

        SwitchChanges changes = SwitchDiff.Compare(Nat, updated);
        Assert.True(changes.HasFlag(SwitchChanges.Ports));
        Assert.True(changes.HasFlag(SwitchChanges.HostAddress));
        Assert.True(changes.HasFlag(SwitchChanges.Nat));
        Assert.False(changes.HasFlag(SwitchChanges.PortForwards));
    }

    /// <summary>
    /// Makes sure that a rename is only a name change. The host adapter keeps its address.
    /// </summary>
    [Fact]
    public void Rename_IsOnlyAName()
    {
        Assert.Equal(SwitchChanges.Name, SwitchDiff.Compare(Nat, Nat with { Name = "Lab NAT" }));
    }

    /// <summary>
    /// Makes sure that a new physical adapter changes the ports, and a new host adapter gets its VLAN again.
    /// </summary>
    [Fact]
    public void NewAdapter_ChangesPortsAndKeepsVlan()
    {
        var external = new VirtualSwitch
        {
            Id = "2F1A6C3E-1B7D-4E8A-9C11-5D2E7F0A1B01",
            Name = "LAN",
            Type = SwitchType.External,
            ExternalAdapterId = "A",
            AllowManagementOS = true,
            ManagementVlanId = 20,
        };

        Assert.Equal(
            SwitchChanges.Ports | SwitchChanges.ManagementVlan,
            SwitchDiff.Compare(external, external with { ExternalAdapterId = "B" }));
    }

    /// <summary>
    /// Makes sure that SR-IOV and the bandwidth mode are reported as creation-only changes.
    /// </summary>
    [Fact]
    public void Iov_IsCreationOnly()
    {
        Assert.Equal(SwitchChanges.CreationOnly, SwitchDiff.Compare(Nat, Nat with { IovEnabled = true }));
        Assert.Equal(SwitchChanges.CreationOnly, SwitchDiff.Compare(Nat, Nat with { BandwidthMode = BandwidthMode.Weight }));
    }

    /// <summary>
    /// Makes sure that different line ends in the notes are not a change.
    /// </summary>
    [Fact]
    public void NotesLineEnds_AreNotChanges()
    {
        VirtualSwitch a = Nat with { Notes = "one\r\ntwo" };
        VirtualSwitch b = Nat with { Notes = "one\ntwo\n" };
        Assert.Equal(SwitchChanges.None, SwitchDiff.Compare(a, b));
    }

    /// <summary>
    /// Parses CIDR text for the test data.
    /// </summary>
    /// <param name="cidr">The CIDR text.</param>
    /// <returns>The subnet.</returns>
    internal static Ipv4Subnet Subnet(string cidr)
    {
        Assert.True(Ipv4Subnet.TryParseCidr(cidr, out Ipv4Subnet subnet));
        return subnet;
    }
}
