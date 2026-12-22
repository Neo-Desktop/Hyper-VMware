using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using HyperVmware.Cli.Guest;
using HyperVmware.Services;
using HyperVmware.Usb;
using HyperVmware.Usb.Guest;

namespace HyperVmware.Cli.Tests;

/// <summary>
/// Tests for <see cref="PowerShellDirectSessionService"/>. They run the real scripts in PowerShell. Replacement functions take
/// the place of the session commands, so that the "guest" is this computer and Hyper-V is not necessary.
/// On Windows the tests use Windows PowerShell 5.1, as hvrun does. On Linux they use pwsh.
/// </summary>
public sealed class PowerShellDirectSessionServiceTests : IDisposable
{
    private const string VmId = "5B6E8A52-1E0D-4C66-9B41-7D2B5F2A9C10";

    /// <summary>The functions that replace the session commands.</summary>
    private const string Replacements = """
        function New-PSSession { param($VMId, $Credential)
            if ($Credential.UserName -ne 'admin') { throw "refused $($Credential.UserName) $($Credential.GetNetworkCredential().Password) $VMId" }
            'session'
        }
        function Remove-PSSession { param($Session) }
        function Invoke-Command { param($Session, [object[]]$ArgumentList, $ScriptBlock) & $ScriptBlock @ArgumentList }
        function Invoke-CimMethod { param($ClassName, $MethodName, $Arguments) throw "started $($Arguments.CommandLine)" }
        function Copy-Item { param($FromSession, $LiteralPath, $Destination, [switch]$Force)
            Microsoft.PowerShell.Management\Copy-Item -LiteralPath $LiteralPath -Destination $Destination -Force:$Force
        }

        """;

    private static readonly GuestCredential Admin = new("admin", string.Empty);

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("hvrun-tests-");

    /// <summary>Deletes the test folder.</summary>
    public void Dispose() => _folder.Delete(recursive: true);

    /// <summary>A program gives its exit code and both output streams.</summary>
    [Fact]
    public async Task RunsProgram()
    {
        GuestProgramResult result = await Service().RunProgramAsync(
            VmId, Admin, Shell("echo out& echo err>&2& exit 3", "echo out; echo err >&2; exit 3"), TestContext.Current.CancellationToken);
        Assert.Equal(3, result.ExitCode);
        Assert.Equal("out", result.Output.Trim());
        Assert.Equal("err", result.Error.Trim());
    }

    /// <summary>A large output on the error stream does not stop the program.</summary>
    [Fact]
    public async Task LargeErrorOutput()
    {
        GuestProgramResult result = await Service().RunProgramAsync(
            VmId,
            Admin,
            Shell("for /L %i in (1,1,20000) do @echo 0123456789>&2", "i=0; while [ $i -lt 20000 ]; do echo 0123456789 >&2; i=$((i+1)); done"),
            TestContext.Current.CancellationToken);
        Assert.True(result.Error.Length >= 220_000);
    }

    /// <summary>Without a wait, WMI gets the command line with quotes.</summary>
    [Fact]
    public async Task NoWaitUsesWmi()
    {
        string path = Path.Combine(_folder.FullName, "my program");
        await File.WriteAllTextAsync(path, string.Empty, TestContext.Current.CancellationToken);
        HyperVServiceException error = await Assert.ThrowsAsync<HyperVServiceException>(() => Service().RunProgramAsync(
            VmId, Admin, new GuestProgram(path, ["a b", "c"], Wait: false), TestContext.Current.CancellationToken));
        Assert.EndsWith($"started \"{path}\" \"a b\" c", error.Message);
    }

    /// <summary>A missing program gives a clear message.</summary>
    [Fact]
    public async Task MissingProgram()
    {
        HyperVServiceException error = await Assert.ThrowsAsync<HyperVServiceException>(() => Service().RunProgramAsync(
            VmId, Admin, new GuestProgram(Path.Combine(_folder.FullName, "none.exe"), []), TestContext.Current.CancellationToken));
        Assert.Contains("does not exist in the guest", error.Message);
    }

    /// <summary>The account data keeps quotes and characters that are not ASCII. A sign-in error goes to the user.</summary>
    [Fact]
    public async Task AccountTextIsExact()
    {
        HyperVServiceException error = await Assert.ThrowsAsync<HyperVServiceException>(() => Service().RunProgramAsync(
            VmId, new GuestCredential("Jörg", "p'ä\"$x`"), new GuestProgram("x", []), TestContext.Current.CancellationToken));
        Assert.EndsWith($"refused Jörg p'ä\"$x` {VmId}", error.Message);
    }

    /// <summary>A copy replaces the old file. A path with wildcard characters is exact.</summary>
    [Fact]
    public async Task CopiesFile()
    {
        string source = Path.Combine(_folder.FullName, "a [1].txt");
        string target = Path.Combine(_folder.FullName, "b [2].txt");
        await File.WriteAllTextAsync(source, "new", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(target, "old", TestContext.Current.CancellationToken);

        await Service().CopyFromGuestAsync(VmId, Admin, source, target, TestContext.Current.CancellationToken);
        Assert.Equal("new", await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken));
        Assert.Equal(2, _folder.GetFiles().Length);
    }

    /// <summary>A copy of a missing file keeps the old file.</summary>
    [Fact]
    public async Task MissingFileKeepsTarget()
    {
        string target = Path.Combine(_folder.FullName, "b.txt");
        await File.WriteAllTextAsync(target, "old", TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<HyperVServiceException>(() => Service().CopyFromGuestAsync(
            VmId, Admin, Path.Combine(_folder.FullName, "none"), target, TestContext.Current.CancellationToken));
        Assert.Equal("old", await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken));
    }

    /// <summary>A remote host is refused before PowerShell starts.</summary>
    [Fact]
    public async Task RemoteHostRefused()
    {
        var service = new PowerShellDirectSessionService(new HostConnection("hv01"), new ReplacingRunner(), "does-not-exist");
        HyperVServiceException error = await Assert.ThrowsAsync<HyperVServiceException>(() => service.RunProgramAsync(
            VmId, Admin, new GuestProgram("x", []), TestContext.Current.CancellationToken));
        Assert.Contains("this computer", error.Message);
    }

    /// <summary>
    /// Makes the service with the replacement functions. Skips the test when this computer has no PowerShell.
    /// </summary>
    /// <returns>The service.</returns>
    private static PowerShellDirectSessionService Service()
    {
        string powerShell = OperatingSystem.IsWindows() ? "powershell.exe" : "pwsh";
        try
        {
            using Process? probe = Process.Start(new ProcessStartInfo(powerShell, "-NoProfile -Command exit") { UseShellExecute = false });
            probe?.WaitForExit();
        }
        catch (Win32Exception)
        {
            Assert.Skip($"{powerShell} is not installed.");
        }

        return new PowerShellDirectSessionService(HostConnection.Local, new ReplacingRunner(), powerShell);
    }

    /// <summary>
    /// Makes a program that runs a command in the shell of this computer.
    /// </summary>
    /// <param name="windows">The command for cmd.exe.</param>
    /// <param name="linux">The command for sh.</param>
    /// <returns>The program.</returns>
    private static GuestProgram Shell(string windows, string linux) => OperatingSystem.IsWindows()
        ? new GuestProgram(Environment.GetEnvironmentVariable("ComSpec")!, ["/c", windows])
        : new GuestProgram("/bin/sh", ["-c", linux]);

    /// <summary>
    /// Runs PowerShell with the replacement functions before the script.
    /// </summary>
    private sealed class ReplacingRunner : IProcessRunner
    {
        private readonly ProcessRunner _inner = new();

        /// <inheritdoc />
        public Task<ProcessResult> RunAsync(
            string fileName, IReadOnlyList<string> arguments, string? standardInput = null, bool elevate = false, CancellationToken cancellationToken = default)
        {
            string script = Encoding.Unicode.GetString(Convert.FromBase64String(arguments[^1]));
            return _inner.RunAsync(fileName, PowerShellDirectAttacher.Arguments(Replacements + script), standardInput, elevate, cancellationToken);
        }
    }
}
