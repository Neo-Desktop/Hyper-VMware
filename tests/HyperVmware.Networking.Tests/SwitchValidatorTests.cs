using HyperVmware.Networking;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for <see cref="SwitchValidator"/> and <see cref="SubnetPlanner"/>.
/// </summary>
public class SwitchValidatorTests
{
    /// <summary>
    /// Makes sure that a correct NAT switch has no problems.
    /// </summary>
    [Fact]
    public void CorrectNat_IsValid()
    {
        VirtualSwitch nat = NewNat("NAT", "192.168.100.1/24");
        Assert.Empty(SwitchValidator.Validate(nat, Array.Empty<VirtualSwitch>()));
    }

    /// <summary>
    /// Makes sure that the validator finds the common mistakes.
    /// </summary>
    [Fact]
    public void CommonMistakes_AreReported()
    {
        Assert.NotEmpty(SwitchValidator.Validate(new VirtualSwitch { Name = " " }, Array.Empty<VirtualSwitch>()));
        Assert.NotEmpty(SwitchValidator.Validate(new VirtualSwitch { Name = "X", Type = SwitchType.External }, Array.Empty<VirtualSwitch>()));
        Assert.NotEmpty(SwitchValidator.Validate(new VirtualSwitch { Name = "X", Type = SwitchType.Nat }, Array.Empty<VirtualSwitch>()));
        Assert.NotEmpty(SwitchValidator.Validate(NewNat("X", "192.168.100.0/24"), Array.Empty<VirtualSwitch>()));
        Assert.NotEmpty(SwitchValidator.Validate(new VirtualSwitch { Name = "X", ManagementVlanId = 5000 }, Array.Empty<VirtualSwitch>()));
        Assert.NotEmpty(SwitchValidator.Validate(
            new VirtualSwitch { Name = "X", Type = SwitchType.Private, ManagementVlanId = 10 }, Array.Empty<VirtualSwitch>()));
    }

    /// <summary>
    /// Makes sure that a duplicate name and an overlapping subnet are found.
    /// </summary>
    [Fact]
    public void ConflictsWithOtherSwitches_AreReported()
    {
        VirtualSwitch existing = NewNat("NAT", "192.168.100.1/24") with { Id = "11111111-1111-1111-1111-111111111111" };
        VirtualSwitch candidate = NewNat("nat", "192.168.100.50/24");

        IReadOnlyList<string> errors = SwitchValidator.Validate(candidate, new[] { existing, candidate });

        Assert.Contains(errors, e => e.Contains("same name", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("overlaps", StringComparison.Ordinal));
    }

    /// <summary>
    /// Makes sure that two external switches cannot use the same physical adapter.
    /// </summary>
    [Fact]
    public void SharedPhysicalAdapter_IsReported()
    {
        var a = new VirtualSwitch { Id = "11111111-1111-1111-1111-111111111111", Name = "A", Type = SwitchType.External, ExternalAdapterId = "nic" };
        var b = new VirtualSwitch { Name = "B", Type = SwitchType.External, ExternalAdapterId = "NIC" };

        Assert.Contains(SwitchValidator.Validate(b, new[] { a, b }), e => e.Contains("same physical adapter", StringComparison.Ordinal));
    }

    /// <summary>
    /// Makes sure that bad port forwarding rules are found.
    /// </summary>
    [Fact]
    public void BadRules_AreReported()
    {
        VirtualSwitch nat = NewNat("NAT", "192.168.100.1/24") with
        {
            PortForwards = new[]
            {
                new PortForward(ForwardProtocol.Tcp, 80, "192.168.100.10", 80),
                new PortForward(ForwardProtocol.Tcp, 80, "192.168.100.11", 80),
                new PortForward(ForwardProtocol.Tcp, 70000, "192.168.100.12", 80),
                new PortForward(ForwardProtocol.Udp, 53, "10.0.0.1", 53),
                new PortForward(ForwardProtocol.Udp, 54, "not-an-ip", 53),
            },
        };

        IReadOnlyList<string> errors = SwitchValidator.Validate(nat, Array.Empty<VirtualSwitch>());

        Assert.Contains(errors, e => e.Contains("same host port", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("from 1 to 65535", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("not in the subnet", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("not a correct IPv4 address", StringComparison.Ordinal));
    }

    /// <summary>
    /// Makes sure that the planner skips the subnets that are in use.
    /// </summary>
    [Fact]
    public void SubnetPlanner_SkipsUsedSubnets()
    {
        Ipv4Subnet? first = SubnetPlanner.SuggestFree(Array.Empty<Ipv4Subnet>());
        Assert.Equal("192.168.100.1/24", first?.ToString());

        Ipv4Subnet? next = SubnetPlanner.SuggestFree(new[]
        {
            SwitchDiffTests.Subnet("192.168.100.1/24"),
            SwitchDiffTests.Subnet("192.168.101.7/24"),
        });
        Assert.Equal("192.168.102.1/24", next?.ToString());

        Assert.Null(SubnetPlanner.SuggestFree(new[] { SwitchDiffTests.Subnet("192.168.0.1/16") }));
    }

    /// <summary>
    /// Makes a new NAT switch for the tests.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="cidr">The gateway address and prefix.</param>
    /// <returns>The switch.</returns>
    private static VirtualSwitch NewNat(string name, string cidr) => new()
    {
        Name = name,
        Type = SwitchType.Nat,
        Subnet = SwitchDiffTests.Subnet(cidr),
    };
}
