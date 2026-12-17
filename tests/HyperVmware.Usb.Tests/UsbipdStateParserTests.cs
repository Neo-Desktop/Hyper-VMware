using System.Net;

namespace HyperVmware.Usb.Tests;

/// <summary>
/// Tests for <see cref="UsbipdStateParser"/>.
/// </summary>
public sealed class UsbipdStateParserTests
{
    /// <summary>A sample output of "usbipd state" from usbipd-win 5.</summary>
    internal const string Sample = """
        {
          "Devices": [
            {
              "BusId": "1-4",
              "ClientIPAddress": null,
              "Description": "USB Input Device",
              "InstanceId": "USB\\VID_046D&PID_C52B\\5&2D3A1F0&0&4",
              "IsForced": false,
              "PersistedGuid": null,
              "StubInstanceId": null
            },
            {
              "BusId": "2-1",
              "ClientIPAddress": "172.20.48.10",
              "Description": "SanDisk Ultra",
              "InstanceId": "USB\\VID_0781&PID_5591\\4C53",
              "IsForced": true,
              "PersistedGuid": "6c1b39a4-1b7c-4bd5-9e2c-6a2d1f0b1a77",
              "StubInstanceId": "USB\\Vid_80EE&Pid_CAFE\\4C53"
            },
            {
              "BusId": null,
              "ClientIPAddress": null,
              "Description": "Arduino Uno",
              "InstanceId": "USB\\VID_2341&PID_0043\\8573",
              "IsForced": false,
              "PersistedGuid": "0b3e0f3c-2e9b-4f1f-9a0a-3f0f1a2b3c4d",
              "StubInstanceId": null
            }
          ]
        }
        """;

    /// <summary>Checks that all fields of all devices are read.</summary>
    [Fact]
    public void ParsesAllDevices()
    {
        IReadOnlyList<UsbDevice> devices = UsbipdStateParser.Parse(Sample);

        Assert.Equal(3, devices.Count);
        Assert.Equal(new UsbDevice("1-4", "USB Input Device", @"USB\VID_046D&PID_C52B\5&2D3A1F0&0&4", false, false, null), devices[0]);
        Assert.Equal(UsbDeviceState.NotShared, devices[0].State);
        Assert.Equal("046d:c52b", devices[0].HardwareId.ToString());

        Assert.Equal(UsbDeviceState.Attached, devices[1].State);
        Assert.True(devices[1].IsForced);
        Assert.Equal(IPAddress.Parse("172.20.48.10"), devices[1].ClientAddress);

        Assert.Null(devices[2].BusId);
        Assert.Equal(UsbDeviceState.Disconnected, devices[2].State);
    }

    /// <summary>Checks that the parser ignores the case of names and unknown properties.</summary>
    [Fact]
    public void IgnoresCaseAndUnknownProperties()
    {
        const string json = """{"version":7,"devices":[{"busId":"3-12","description":"Hub","extra":{"a":[1,2]},"persistedGuid":"x"}]}""";
        UsbDevice device = Assert.Single(UsbipdStateParser.Parse(json));
        Assert.Equal("3-12", device.BusId);
        Assert.True(device.IsShared);
        Assert.Equal(UsbDeviceState.Shared, device.State);
    }

    /// <summary>Checks that a special bus ID such as "IncompatibleHub" gives a device without a bus ID.</summary>
    [Fact]
    public void IncompatibleHubHasNoBusId()
    {
        UsbDevice device = Assert.Single(UsbipdStateParser.Parse("""{"Devices":[{"BusId":"IncompatibleHub","Description":"x"}]}"""));
        Assert.Null(device.BusId);
    }

    /// <summary>Checks that an empty list is valid.</summary>
    [Fact]
    public void EmptyList() => Assert.Empty(UsbipdStateParser.Parse("""{"Devices":[]}"""));

    /// <summary>Checks that bad input gives a <see cref="UsbPassthroughException"/>.</summary>
    /// <param name="json">The bad input.</param>
    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"Devices":{}}""")]
    [InlineData("""{"Devices":[{"BusId":5}]}""")]
    [InlineData("""{"Devices":[""")]
    public void BadInputThrows(string json) => Assert.Throws<UsbPassthroughException>(() => UsbipdStateParser.Parse(json));
}
