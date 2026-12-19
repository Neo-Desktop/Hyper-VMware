using HyperVmware.Networking.FibreChannel;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the virtual Fibre Channel rules: world wide names, address sets and ranges, and the virtual SAN checks and changes.
/// </summary>
public class FibreChannelTests
{
    private static readonly HostFcPort PortA = new("switch-a", "HBA Port 1", "20000090FA9C1A10", "10000090FA9C1A10", true);
    private static readonly HostFcPort PortB = new("switch-b", "HBA Port 2", "20000090FA9C1A11", "10000090FA9C1A11", true);

    /// <summary>
    /// Makes sure that names with separators and lower case letters read as 16 upper case digits, and that bad names are refused.
    /// </summary>
    /// <param name="text">The input.</param>
    /// <param name="valid">True when the name is correct.</param>
    [Theory]
    [InlineData("c0:03:ff:00:00:ff:ff:00", true)]
    [InlineData("C003FF0000FFFF00", true)]
    [InlineData("C0-03-FF-00-00-FF-FF-00", true)]
    [InlineData("0000000000000000", false)]
    [InlineData("C003FF0000FFFF0", false)]
    [InlineData("C003FF0000FFFF0G", false)]
    [InlineData("", false)]
    public void WorldWideNameValidity(string text, bool valid)
    {
        Assert.Equal(valid, WorldWideName.IsValid(text));
    }

    /// <summary>
    /// Makes sure that the format with colons and the format of Hyper-V go both ways.
    /// </summary>
    [Fact]
    public void WorldWideNameFormats()
    {
        Assert.Equal("C0:03:FF:00:00:FF:FF:00", WorldWideName.Format("c003ff0000ffff00"));
        Assert.Equal("C003FF0000FFFF00", WorldWideName.Normalize("C0:03:FF:00:00:FF:FF:00"));
        Assert.Equal("C003FF0000FFFF00", WorldWideName.ToText(0xC003FF0000FFFF00));
        Assert.Equal("bad", WorldWideName.Format("bad"));
    }

    /// <summary>
    /// Makes sure that an empty set is automatic and correct, and that a set needs four names and two different port names.
    /// </summary>
    [Fact]
    public void AddressSetChecks()
    {
        Assert.True(FcAddressSet.Automatic.IsAutomatic);
        Assert.Empty(FcAddressSet.Automatic.Validate());

        var good = new FcAddressSet("C003FF0000FFFF00", "C003FF2F00A70000", "C003FF0000FFFF00", "C003FF2F00A70001");
        Assert.Empty(good.Validate());

        FcAddressSet samePorts = good with { PortB = good.PortA };
        FcAddressSet missingNode = good with { NodeB = string.Empty };
        Assert.Contains(samePorts.Validate(), e => e.Contains("must be different", StringComparison.Ordinal));
        Assert.Single(missingNode.Validate());
    }

    /// <summary>
    /// Makes sure that the range gives the first two free port names and skips the names that are in use.
    /// </summary>
    [Fact]
    public void RangeGivesFreeNames()
    {
        var range = new FcAddressRange("C003FF0000FFFF00", "C003FF2F00A70000", "C003FF2F00A700FF");

        FcAddressSet? first = range.Next(Array.Empty<string>());
        Assert.NotNull(first);
        Assert.Equal("C003FF2F00A70000", first.PortA);
        Assert.Equal("C003FF2F00A70001", first.PortB);
        Assert.Equal("C003FF0000FFFF00", first.NodeA);

        FcAddressSet? next = range.Next(["c0:03:ff:2f:00:a7:00:00", "C003FF2F00A70002"]);
        Assert.NotNull(next);
        Assert.Equal("C003FF2F00A70001", next.PortA);
        Assert.Equal("C003FF2F00A70003", next.PortB);
    }

    /// <summary>
    /// Makes sure that a full range gives no names, also when the range ends at the highest name.
    /// </summary>
    [Fact]
    public void FullRangeGivesNothing()
    {
        var small = new FcAddressRange("C003FF0000FFFF00", "C003FF2F00A70000", "C003FF2F00A70001");
        Assert.Null(small.Next(["C003FF2F00A70001"]));

        var top = new FcAddressRange("C003FF0000FFFF00", "FFFFFFFFFFFFFFFE", "FFFFFFFFFFFFFFFF");
        Assert.NotNull(top.Next(Array.Empty<string>()));
        Assert.Null(top.Next(["FFFFFFFFFFFFFFFF"]));
    }

    /// <summary>
    /// Makes sure that the range checks find bad names and a reversed range.
    /// </summary>
    [Fact]
    public void RangeChecks()
    {
        Assert.Empty(new FcAddressRange("C003FF0000FFFF00", "C003FF2F00A70000", "C003FF2F00A7FFFF").Validate());
        Assert.Single(new FcAddressRange("C003FF0000FFFF00", "C003FF2F00A7FFFF", "C003FF2F00A70000").Validate());
        Assert.Single(new FcAddressRange("bad", "C003FF2F00A70000", "C003FF2F00A7FFFF").Validate());
    }

    /// <summary>
    /// Makes sure that the SAN checks find an empty name, a duplicate name, a SAN without ports, an unknown port and a port in two SANs.
    /// </summary>
    [Fact]
    public void SanChecks()
    {
        HostFcPort[] ports = [PortA, PortB];
        Assert.Empty(VirtualSanValidator.Validate([new VirtualSan("Fabric A", string.Empty, [PortA.Id]), new VirtualSan("Fabric B", string.Empty, [PortB.Id])], ports));

        IReadOnlyList<string> errors = VirtualSanValidator.Validate(
            [
                new VirtualSan(" ", string.Empty, [PortA.Id]),
                new VirtualSan("Fabric", string.Empty, []),
                new VirtualSan("fabric", string.Empty, ["missing"]),
                new VirtualSan("Other", string.Empty, [PortA.Id]),
            ],
            ports);

        Assert.Contains(errors, e => e.Contains("Type a name", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("same name", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("one or more Fibre Channel ports", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("not on the host", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("only one virtual SAN", StringComparison.Ordinal));
    }

    /// <summary>
    /// Makes sure that the comparison finds removed, added and changed SANs, and that the port order is not a change.
    /// </summary>
    [Fact]
    public void SanChanges()
    {
        VirtualSan[] original =
        [
            new("Keep", string.Empty, [PortA.Id, PortB.Id]),
            new("Change", string.Empty, [PortA.Id]),
            new("Remove", string.Empty, [PortB.Id]),
        ];
        VirtualSan[] edited =
        [
            new("Keep", string.Empty, [PortB.Id, PortA.Id]),
            new("Change", "New notes", [PortA.Id]),
            new("Add", string.Empty, [PortB.Id]),
        ];

        VirtualSanChanges changes = VirtualSanChanges.Compare(original, edited);

        Assert.Equal("Remove", Assert.Single(changes.Removed).Name);
        Assert.Equal("Add", Assert.Single(changes.Added).Name);
        Assert.Equal("Change", Assert.Single(changes.Changed).Name);
        Assert.True(VirtualSanChanges.Compare(original, original).IsEmpty);
    }
}
