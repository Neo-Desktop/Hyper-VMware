using HyperVmware.Performance;
using Xunit;

namespace HyperVmware.Performance.Tests;

/// <summary>
/// Tests for the guest address list and the counter instance names.
/// </summary>
public class GuestAndCounterTests
{
    private const string VmId = "6F1C3E2A-0B4D-4E8F-9A1B-2C3D4E5F6071";

    /// <summary>
    /// Makes sure that IPv4 addresses come first, and that link-local, loopback, bad and duplicate entries are removed.
    /// </summary>
    [Fact]
    public void SelectsAndSortsAddresses()
    {
        string[] reported =
        [
            "fe80::215:5dff:fe00:1",
            "2001:db8::20",
            "192.168.1.20",
            "127.0.0.1",
            "not an address",
            "10.0.0.5",
            "192.168.1.20",
            "::1",
        ];

        Assert.Equal(new[] { "192.168.1.20", "10.0.0.5", "2001:db8::20" }, GuestAddressFormat.Select(reported));
        Assert.Equal("192.168.1.20, 10.0.0.5, 2001:db8::20", GuestAddressFormat.Text(reported, "-"));
    }

    /// <summary>
    /// Makes sure that the empty text is used when no address is left.
    /// </summary>
    [Fact]
    public void EmptyAddressText()
    {
        Assert.Equal("none", GuestAddressFormat.Text(null, "none"));
        Assert.Equal("none", GuestAddressFormat.Text(["fe80::1", "0.0.0.0"], "none"));
    }

    /// <summary>
    /// Makes sure that a storage device instance matches the disk path with any case and with dashes for separators.
    /// </summary>
    [Fact]
    public void MatchesDiskInstances()
    {
        string[] disks = [@"D:\Hyper-V\Web\web.vhdx", @"\\nas\vms\data.vhdx"];

        Assert.True(PerfInstanceNames.IsDiskOf("D:-Hyper-V-Web-web.vhdx", disks));
        Assert.True(PerfInstanceNames.IsDiskOf("d:-hyper-v-web-WEB.VHDX", disks));
        Assert.True(PerfInstanceNames.IsDiskOf("--nas-vms-data.vhdx", disks));
        Assert.False(PerfInstanceNames.IsDiskOf("D:-Hyper-V-Db-db.vhdx", disks));
        Assert.False(PerfInstanceNames.IsDiskOf("D:-Hyper-V-Web-web.vhdx", []));
    }

    /// <summary>
    /// Makes sure that a network adapter instance matches by GUID, and by name only when the instance has no GUID.
    /// </summary>
    [Fact]
    public void MatchesAdapterInstances()
    {
        Assert.True(PerfInstanceNames.IsAdapterOf($"web_Network Adapter_{VmId.ToLowerInvariant()}--1A2B", VmId, "web"));
        Assert.True(PerfInstanceNames.IsAdapterOf("web_Network Adapter", VmId, "web"));
        Assert.False(PerfInstanceNames.IsAdapterOf("web_Network Adapter_00000000-0000-0000-0000-000000000000--1A2B", VmId, "web"));
        Assert.False(PerfInstanceNames.IsAdapterOf("web2_Network Adapter", VmId, "web"));
        Assert.False(PerfInstanceNames.IsAdapterOf("_Network Adapter", VmId, string.Empty));
    }
}
