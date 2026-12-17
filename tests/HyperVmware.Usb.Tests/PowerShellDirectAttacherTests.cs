using System.Net;
using System.Text;
using HyperVmware.Usb.Guest;

namespace HyperVmware.Usb.Tests;

/// <summary>
/// Tests for <see cref="PowerShellDirectAttacher"/>.
/// </summary>
public sealed class PowerShellDirectAttacherTests
{
    private const string VmId = "5B6E8A52-1E0D-4C66-9B41-7D2B5F2A9C10";

    private static GuestAttachRequest Request(GuestCredential? credential = null) =>
        new(VmId, IPAddress.Parse("172.20.48.1"), "1-4", credential ?? new GuestCredential(@".\Admin", "p@ss 'word'"));

    /// <summary>Checks that the script has the values, and not the password.</summary>
    [Fact]
    public void ScriptHasValuesButNoPassword()
    {
        string script = PowerShellDirectAttacher.BuildScript(Request());
        Assert.Contains("-VMId '5b6e8a52-1e0d-4c66-9b41-7d2b5f2a9c10'", script);
        Assert.Contains("-ArgumentList '172.20.48.1', '1-4'", script);
        Assert.Contains("Code = 9009", script);
        Assert.DoesNotContain("p@ss", script);
    }

    /// <summary>Checks that a VM ID that is not a GUID is refused, so that it cannot change the script.</summary>
    [Fact]
    public void BadVmIdRejected() =>
        Assert.Throws<ArgumentException>(() => PowerShellDirectAttacher.BuildScript(Request() with { VmId = "x'; Remove-Item C:\\ -Recurse; '" }));

    /// <summary>Checks the process arguments and that the account goes through the standard input.</summary>
    [Fact]
    public async Task RunsPowerShellWithCredentialOnStandardInput()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Ok());
        await new PowerShellDirectAttacher(runner).AttachAsync(Request(), TestContext.Current.CancellationToken);

        var call = Assert.Single(runner.Calls);
        Assert.Equal("powershell.exe", call.File);
        Assert.Equal(["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand"], call.Arguments.Take(5));
        string decoded = Encoding.Unicode.GetString(Convert.FromBase64String(call.Arguments[5]));
        Assert.Equal(PowerShellDirectAttacher.BuildScript(Request()), decoded);
        Assert.Equal(".\\Admin\np@ss 'word'\n", call.Input);
        Assert.False(call.Elevate);
        Assert.DoesNotContain(call.Arguments, a => a.Contains("p@ss"));
    }

    /// <summary>Checks the message when the guest has no USB/IP client.</summary>
    [Fact]
    public async Task ClientMissing()
    {
        var runner = new FakeProcessRunner(_ => new ProcessResult(PowerShellDirectAttacher.ClientMissingExitCode, "", ""));
        var ex = await Assert.ThrowsAsync<UsbPassthroughException>(() => new PowerShellDirectAttacher(runner).AttachAsync(Request(), TestContext.Current.CancellationToken));
        Assert.Contains("usbip-win2", ex.Message);
    }

    /// <summary>Checks that a missing account or a line break in the account is refused before PowerShell starts.</summary>
    [Fact]
    public async Task BadCredentialRejected()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Ok());
        var attacher = new PowerShellDirectAttacher(runner);
        await Assert.ThrowsAsync<UsbPassthroughException>(() => attacher.AttachAsync(Request() with { Credential = null }, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<UsbPassthroughException>(() => attacher.AttachAsync(Request(new GuestCredential("a", "b\nc")), TestContext.Current.CancellationToken));
        Assert.Empty(runner.Calls);
    }

    /// <summary>Checks that the credential text form hides the password.</summary>
    [Fact]
    public void CredentialToStringHidesPassword() => Assert.DoesNotContain("secret", new GuestCredential("u", "secret").ToString());
}
