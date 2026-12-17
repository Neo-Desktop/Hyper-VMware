using HyperVmware.Networking;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for <see cref="Ipv4Subnet"/>.
/// </summary>
public class Ipv4SubnetTests
{
    /// <summary>
    /// Makes sure that the parser accepts correct dotted-decimal text.
    /// </summary>
    /// <param name="text">The address text.</param>
    /// <param name="expected">The expected 32-bit value.</param>
    [Theory]
    [InlineData("0.0.0.0", 0u)]
    [InlineData("192.168.100.1", 0xC0A86401u)]
    [InlineData("255.255.255.255", 0xFFFFFFFFu)]
    [InlineData(" 10.0.0.1 ", 0x0A000001u)]
    public void TryParseAddress_AcceptsCorrectText(string text, uint expected)
    {
        Assert.True(Ipv4Subnet.TryParseAddress(text, out uint value));
        Assert.Equal(expected, value);
    }

    /// <summary>
    /// Makes sure that the parser rejects text that is not a strict IPv4 address.
    /// </summary>
    /// <param name="text">The address text.</param>
    [Theory]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("1.2.3")]
    [InlineData("1.2.3.4.5")]
    [InlineData("256.0.0.1")]
    [InlineData("01.2.3.4")]
    [InlineData("1..3.4")]
    [InlineData("1.2.3.")]
    [InlineData("a.b.c.d")]
    [InlineData("1.2.3.-4")]
    public void TryParseAddress_RejectsBadText(string text)
    {
        Assert.False(Ipv4Subnet.TryParseAddress(text, out _));
    }

    /// <summary>
    /// Makes sure that a mask with one bits that are not contiguous is rejected.
    /// </summary>
    [Fact]
    public void TryParse_RejectsNonContiguousMask()
    {
        Assert.False(Ipv4Subnet.TryParse("10.0.0.1", "255.0.255.0", out _));
    }

    /// <summary>
    /// Makes sure that the computed values of a subnet are correct.
    /// </summary>
    [Fact]
    public void ComputedValues_AreCorrect()
    {
        Assert.True(Ipv4Subnet.TryParse("192.168.100.1", "255.255.255.0", out Ipv4Subnet subnet));

        Assert.Equal(24, subnet.PrefixLength);
        Assert.Equal("192.168.100.0/24", subnet.NetworkText);
        Assert.Equal("255.255.255.0", subnet.MaskText);
        Assert.Equal("192.168.100.1/24", subnet.ToString());
        Assert.True(subnet.IsHostAddress);
        Assert.True(Ipv4Subnet.TryParseAddress("192.168.100.200", out uint inside));
        Assert.True(subnet.Contains(inside));
        Assert.True(Ipv4Subnet.TryParseAddress("192.168.101.1", out uint outside));
        Assert.False(subnet.Contains(outside));
    }

    /// <summary>
    /// Makes sure that the network and broadcast addresses are not host addresses.
    /// </summary>
    /// <param name="cidr">The CIDR text.</param>
    /// <param name="expected">True when the address is a host address.</param>
    [Theory]
    [InlineData("192.168.1.0/24", false)]
    [InlineData("192.168.1.255/24", false)]
    [InlineData("192.168.1.254/24", true)]
    [InlineData("10.0.0.0/31", true)]
    public void IsHostAddress_FollowsTheSubnet(string cidr, bool expected)
    {
        Assert.True(Ipv4Subnet.TryParseCidr(cidr, out Ipv4Subnet subnet));
        Assert.Equal(expected, subnet.IsHostAddress);
    }

    /// <summary>
    /// Makes sure that the overlap check works for nested and separate subnets.
    /// </summary>
    /// <param name="a">The first subnet.</param>
    /// <param name="b">The second subnet.</param>
    /// <param name="expected">True when the subnets overlap.</param>
    [Theory]
    [InlineData("10.0.0.1/8", "10.20.0.1/16", true)]
    [InlineData("10.20.0.1/16", "10.0.0.1/8", true)]
    [InlineData("192.168.1.1/24", "192.168.2.1/24", false)]
    [InlineData("192.168.1.1/24", "192.168.1.200/24", true)]
    public void Overlaps_IsSymmetric(string a, string b, bool expected)
    {
        Assert.True(Ipv4Subnet.TryParseCidr(a, out Ipv4Subnet first));
        Assert.True(Ipv4Subnet.TryParseCidr(b, out Ipv4Subnet second));
        Assert.Equal(expected, first.Overlaps(second));
        Assert.Equal(expected, second.Overlaps(first));
    }

    /// <summary>
    /// Makes sure that a CIDR prefix above 32 is rejected.
    /// </summary>
    [Fact]
    public void TryParseCidr_RejectsLongPrefix()
    {
        Assert.False(Ipv4Subnet.TryParseCidr("10.0.0.0/33", out _));
        Assert.False(Ipv4Subnet.TryParseCidr("10.0.0.0", out _));
    }
}
