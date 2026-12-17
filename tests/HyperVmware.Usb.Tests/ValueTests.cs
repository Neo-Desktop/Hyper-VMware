using System.Net;

namespace HyperVmware.Usb.Tests;

/// <summary>
/// Tests for the small value types: bus IDs, hardware IDs, command lines and versions.
/// </summary>
public sealed class ValueTests
{
    /// <summary>Checks the bus ID rules.</summary>
    /// <param name="text">The text.</param>
    /// <param name="valid">The expected result.</param>
    [Theory]
    [InlineData("1-1", true)]
    [InlineData("12-99", true)]
    [InlineData("0-1", false)]
    [InlineData("1-0", false)]
    [InlineData("01-1", false)]
    [InlineData("100-1", false)]
    [InlineData("1-", false)]
    [InlineData("-1", false)]
    [InlineData("1-2-3", false)]
    [InlineData("1-2 & calc", false)]
    [InlineData("", false)]
    public void BusIdRules(string text, bool valid) => Assert.Equal(valid, UsbBusId.IsValid(text));

    /// <summary>Checks that the hardware ID is read from an instance ID.</summary>
    [Fact]
    public void HardwareIdParse()
    {
        Assert.True(UsbHardwareId.TryParse(@"USB\VID_1050&PID_0407\6&1B4F", out UsbHardwareId id));
        Assert.Equal(new UsbHardwareId(0x1050, 0x0407), id);
        Assert.False(UsbHardwareId.TryParse(@"USB\ROOT_HUB30\4&1", out _));
        Assert.False(UsbHardwareId.TryParse(@"USB\VID_ZZZZ&PID_0001", out _));
    }

    /// <summary>Checks the Windows quoting rules.</summary>
    [Fact]
    public void CommandLineQuoting()
    {
        Assert.Equal("""bind --busid 1-4 "" "a b" "say \"hi\"" "c:\my dir\\" x\y""",
            CommandLine.Join(["bind", "--busid", "1-4", "", "a b", "say \"hi\"", @"c:\my dir\", @"x\y"]));
    }

    /// <summary>Checks the version text forms of usbipd-win.</summary>
    /// <param name="text">The output of "usbipd --version".</param>
    /// <param name="expected">The expected version, or null.</param>
    [Theory]
    [InlineData("5.3.0\r\n", "5.3.0")]
    [InlineData("4.4.0+88.Branch.master.Sha.0123abc", "4.4.0")]
    [InlineData("usbipd", null)]
    public void ParsesVersion(string text, string? expected) =>
        Assert.Equal(expected, UsbipdHostService.ParseVersion(text)?.ToString());

    /// <summary>Checks that an IPv4-mapped IPv6 client address matches the IPv4 guest address.</summary>
    [Fact]
    public void AttachedToMappedAddress()
    {
        var device = new UsbDevice("1-1", "x", "", true, false, IPAddress.Parse("::ffff:10.0.0.5"));
        Assert.True(device.IsAttachedTo([IPAddress.Parse("10.0.0.5")]));
        Assert.False(device.IsAttachedTo([IPAddress.Parse("10.0.0.6")]));
    }
}
