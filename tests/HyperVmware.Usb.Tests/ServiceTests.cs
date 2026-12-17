using System.Net;
using HyperVmware.Usb.Guest;

namespace HyperVmware.Usb.Tests;

/// <summary>
/// Tests for <see cref="UsbipdHostService"/>, <see cref="DemoUsbHostService"/> and <see cref="UsbPassthroughController"/>.
/// </summary>
public sealed class ServiceTests
{
    private const string Exe = @"C:\Program Files\usbipd-win\usbipd.exe";
    private const string VmId = "5b6e8a52-1e0d-4c66-9b41-7d2b5f2a9c10";

    /// <summary>Checks the status when usbipd-win is not installed.</summary>
    [Fact]
    public async Task StatusWhenMissing()
    {
        var service = new UsbipdHostService(new FakeProcessRunner(_ => FakeProcessRunner.Ok()), false, () => null);
        UsbHostStatus status = await service.GetStatusAsync(TestContext.Current.CancellationToken);
        Assert.False(status.IsInstalled);
        Assert.Contains(UsbipdHostService.InstallCommand, status.Message);
        await Assert.ThrowsAsync<UsbPassthroughException>(() => service.GetDevicesAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>Checks the status for an old and a current version.</summary>
    /// <param name="output">The version output.</param>
    /// <param name="ready">The expected ready state.</param>
    [Theory]
    [InlineData("3.2.0", false)]
    [InlineData("5.3.0", true)]
    public async Task StatusVersion(string output, bool ready)
    {
        var service = new UsbipdHostService(new FakeProcessRunner(_ => FakeProcessRunner.Ok(output)), false, () => Exe);
        UsbHostStatus status = await service.GetStatusAsync(TestContext.Current.CancellationToken);
        Assert.Equal(ready, status.IsReady);
        Assert.Equal(output, status.Version);
    }

    /// <summary>Checks that the devices are sorted by bus number, then port number, with unplugged devices last.</summary>
    [Fact]
    public async Task DevicesSorted()
    {
        const string json = """{"Devices":[{"BusId":null,"Description":"B"},{"BusId":"2-10","Description":"x"},{"BusId":null,"Description":"A"},{"BusId":"2-9","Description":"y"},{"BusId":"1-12","Description":"z"}]}""";
        var service = new UsbipdHostService(new FakeProcessRunner(_ => FakeProcessRunner.Ok(json)), false, () => Exe);
        IReadOnlyList<UsbDevice> devices = await service.GetDevicesAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["1-12", "2-9", "2-10", null, null], devices.Select(d => d.BusId));
        Assert.Equal("A", devices[3].Description);
    }

    /// <summary>Checks the bind arguments and the elevation choice.</summary>
    /// <param name="isElevated">True when the application runs as administrator.</param>
    /// <param name="force">The force option.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task ShareArguments(bool isElevated, bool force)
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Ok());
        var service = new UsbipdHostService(runner, isElevated, () => Exe);
        await service.ShareAsync("1-4", force, TestContext.Current.CancellationToken);

        var call = Assert.Single(runner.Calls);
        Assert.Equal(Exe, call.File);
        Assert.Equal(force ? ["bind", "--busid", "1-4", "--force"] : new[] { "bind", "--busid", "1-4" }, call.Arguments);
        Assert.Equal(!isElevated, call.Elevate);
    }

    /// <summary>Checks that a failed command gives an exception with the command and the exit code.</summary>
    [Fact]
    public async Task FailedCommandThrows()
    {
        var service = new UsbipdHostService(new FakeProcessRunner(_ => new ProcessResult(3, "", "access denied")), true, () => Exe);
        var ex = await Assert.ThrowsAsync<UsbPassthroughException>(() => service.DetachAsync("1-4", TestContext.Current.CancellationToken));
        Assert.Contains("usbipd detach --busid 1-4", ex.Message);
        Assert.Contains("access denied", ex.Message);
    }

    /// <summary>Checks that a bad bus ID never reaches the command line.</summary>
    [Fact]
    public async Task BadBusIdRejected()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Ok());
        var service = new UsbipdHostService(runner, true, () => Exe);
        await Assert.ThrowsAsync<ArgumentException>(() => service.UnshareAsync("1-4 --all", TestContext.Current.CancellationToken));
        Assert.Empty(runner.Calls);
    }

    /// <summary>Checks a full automatic connect in demo mode: share, attach, then the state shows the client.</summary>
    [Fact]
    public async Task ConnectAutomatic()
    {
        var host = new DemoUsbHostService();
        var controller = new UsbPassthroughController(host, new DemoGuestAttacher(host), (_, _) => Task.CompletedTask);
        var request = new UsbConnectRequest(VmId, "1-2", IPAddress.Parse("172.20.48.1"), GuestOs.Windows, true, false, null);

        UsbConnectResult result = await controller.ConnectAsync(request, TestContext.Current.CancellationToken);

        Assert.True(result.IsAttached);
        Assert.Equal("usbip.exe attach -r 172.20.48.1 -b 1-2", result.GuestCommand);
        UsbDevice device = (await host.GetDevicesAsync(TestContext.Current.CancellationToken)).Single(d => d.BusId == "1-2");
        Assert.True(device.IsShared);
        Assert.True(device.IsAttachedTo([DemoUsbHostService.DemoGuestAddress]));

        await controller.DisconnectAsync("1-2", TestContext.Current.CancellationToken);
        device = (await host.GetDevicesAsync(TestContext.Current.CancellationToken)).Single(d => d.BusId == "1-2");
        Assert.Equal(UsbDeviceState.Shared, device.State);
    }

    /// <summary>Checks that a connect without an attacher shares the device and gives the Linux command.</summary>
    [Fact]
    public async Task ConnectManualLinux()
    {
        var host = new DemoUsbHostService();
        var controller = new UsbPassthroughController(host, new PowerShellDirectAttacher(new FakeProcessRunner(_ => FakeProcessRunner.Ok())));
        Assert.Null(controller.AttacherFor(GuestOs.Linux, true));
        Assert.Null(controller.AttacherFor(GuestOs.Windows, false));

        var request = new UsbConnectRequest(VmId, "1-5", IPAddress.Parse("10.0.0.1"), GuestOs.Linux, true, false, null);
        UsbConnectResult result = await controller.ConnectAsync(request, TestContext.Current.CancellationToken);

        Assert.False(result.IsAttached);
        Assert.Equal("sudo modprobe vhci-hcd && sudo usbip attach -r 10.0.0.1 -b 1-5", result.GuestCommand);
        Assert.Contains(result.GuestCommand, result.Message);
        Assert.True((await host.GetDevicesAsync(TestContext.Current.CancellationToken)).Single(d => d.BusId == "1-5").IsShared);
    }

    /// <summary>Checks that a device in use by another client is not taken.</summary>
    [Fact]
    public async Task ConnectInUseThrows()
    {
        var host = new DemoUsbHostService();
        var controller = new UsbPassthroughController(host, null);
        var request = new UsbConnectRequest(VmId, "2-3", IPAddress.Parse("10.0.0.1"), GuestOs.Windows, true, false, null);
        var ex = await Assert.ThrowsAsync<UsbPassthroughException>(() => controller.ConnectAsync(request, TestContext.Current.CancellationToken));
        Assert.Contains("in use", ex.Message);
    }

    /// <summary>Checks the result when the guest command runs but the server never shows a client.</summary>
    [Fact]
    public async Task ConnectTimesOut()
    {
        var host = new DemoUsbHostService();
        int waits = 0;
        var attacher = new PowerShellDirectAttacher(new FakeProcessRunner(_ => FakeProcessRunner.Ok()));
        var controller = new UsbPassthroughController(host, attacher, (_, _) => { waits++; return Task.CompletedTask; }) { PollCount = 3 };
        var request = new UsbConnectRequest(VmId, "1-2", IPAddress.Parse("10.0.0.1"), GuestOs.Windows, true, false, new GuestCredential("Admin", "pw"));

        UsbConnectResult result = await controller.ConnectAsync(request, TestContext.Current.CancellationToken);

        Assert.False(result.IsAttached);
        Assert.Equal(3, waits);
        Assert.Contains("3240", result.Message);
    }
}
