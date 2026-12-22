using System.Buffers.Binary;
using System.IO.Compression;
using HyperVmware.Cli.Core;
using HyperVmware.Cli.Guest;
using HyperVmware.Models;
using HyperVmware.Usb.Guest;

namespace HyperVmware.Cli.Tests;

/// <summary>
/// Tests for the commands that use the guest: programs, file copies, the screen and the IP address.
/// </summary>
public sealed class GuestCommandTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("hvrun-tests-");

    /// <summary>Deletes the test folder.</summary>
    public void Dispose() => _folder.Delete(recursive: true);

    private string FilePath(string name) => Path.Combine(_folder.FullName, name);

    /// <summary>runProgramInGuest gives the arguments to the program and writes both output streams.</summary>
    [Fact]
    public async Task RunProgramWritesOutput()
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Win", VmState.Running);
        cli.Host.Guest.ProgramResult = new GuestProgramResult(0, "hello\n", "note\n");

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("-gu", "admin", "-gp", "pw", "runProgramInGuest", "Win", @"C:\a.exe", "-x", "two words"));
        Assert.Equal(new GuestCredential("admin", "pw"), cli.Host.Guest.LastCredential);
        Assert.Equal(@"C:\a.exe", cli.Host.Guest.LastProgram!.Path);
        Assert.Equal(["-x", "two words"], cli.Host.Guest.LastProgram.Arguments);
        Assert.True(cli.Host.Guest.LastProgram.Wait);
        Assert.Equal("hello\n", cli.Out);
        Assert.Equal("note\n", cli.Error);
    }

    /// <summary>A program that fails gives exit code 1 and its own exit code in the message. The password can come from the environment.</summary>
    [Fact]
    public async Task RunProgramReportsExitCode()
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Win", VmState.Running);
        cli.SetEnvironment(CliArguments.GuestPasswordVariable, "from env");
        cli.Host.Guest.ProgramResult = new GuestProgramResult(5, string.Empty, string.Empty);

        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("-gu", "admin", "runProgramInGuest", "Win", "-nowait", @"C:\a.exe"));
        Assert.Equal("Error: Guest program exited with non-zero exit code: 5\n", cli.Error);
        Assert.False(cli.Host.Guest.LastProgram!.Wait);
        Assert.Equal("from env", cli.Host.Guest.LastCredential!.Password);
    }

    /// <summary>The commands that sign in stop before the sign-in when the command line or the state is not correct.</summary>
    [Fact]
    public async Task GuestAccountCommandsCheckFirst()
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Win", VmState.Running);
        cli.Host.AddVm("Off", VmState.Off);

        Assert.Equal(ExitCodes.Usage, await cli.RunAsync("runProgramInGuest", "Win", @"C:\a.exe"));
        Assert.Contains("-gu", cli.Error);
        Assert.Equal(ExitCodes.Usage, await cli.RunAsync("-gu", "a", "runProgramInGuest", "Win", "-interactive", @"C:\a.exe"));
        Assert.Equal(ExitCodes.Usage, await cli.RunAsync("-gu", "a", "runProgramInGuest", "Win", "-noWait"));
        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("-gu", "a", "runProgramInGuest", "Off", @"C:\a.exe"));
        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("-gu", "a", "copyFileFromGuestToHost", "Win", @"C:\a", _folder.FullName));
        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("-gu", "a", "copyFileFromGuestToHost", "Win", @"C:\a", FilePath("none/a")));
        Assert.Empty(cli.Host.Log);
    }

    /// <summary>copyFileFromGuestToHost gives the full path of the new file.</summary>
    [Fact]
    public async Task CopyFromGuest()
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Win", VmState.Running);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("-gu", "a", "-gp", "b", "copyFileFromGuestToHost", "Win", @"C:\log.txt", FilePath("log.txt")));
        Assert.Equal([$@"CopyFrom C:\log.txt {FilePath("log.txt")}"], cli.Host.Log);
    }

    /// <summary>copyFileFromHostToGuest needs no guest account and replaces an existing file.</summary>
    [Fact]
    public async Task CopyToGuest()
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Linux", VmState.Running);
        await File.WriteAllTextAsync(FilePath("a.txt"), "12345", TestContext.Current.CancellationToken);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("CopyFileFromHostToGuest", "Linux", FilePath("a.txt"), "/tmp/a.txt"));
        Assert.Equal(new Sharing.FileCopyItem(FilePath("a.txt"), "/tmp/a.txt", 5, Overwrite: true), cli.Host.LastCopy);

        cli.Host.CopyError = "The disk is full.";
        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("copyFileFromHostToGuest", "Linux", FilePath("a.txt"), "/tmp/a.txt"));
        Assert.Contains("The disk is full.", cli.Error);
        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("copyFileFromHostToGuest", "Linux", FilePath("none"), "/tmp/a.txt"));
    }

    /// <summary>getGuestIPAddress writes an IPv4 address first, and a self-assigned address only when there is no other.</summary>
    [Fact]
    public async Task AddressOrder()
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Web", VmState.Running);

        cli.Host.Guest.Addresses.Enqueue(["fe80::1", "2001:db8::20", "169.254.3.4", "192.168.1.20"]);
        Assert.Equal(ExitCodes.Success, await cli.RunAsync("getGuestIPAddress", "Web"));
        Assert.Equal("192.168.1.20\n", cli.Out);

        cli.Host.Guest.Addresses.Clear();
        cli.Host.Guest.Addresses.Enqueue(["169.254.3.4"]);
        Assert.Equal(ExitCodes.Success, await cli.RunAsync("getGuestIPAddress", "Web"));
        Assert.Equal("169.254.3.4\n", cli.Out);

        cli.Host.Guest.Addresses.Clear();
        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("getGuestIPAddress", "Web"));
    }

    /// <summary>getGuestIPAddress -wait waits for an address that a DHCP server gave, until the time ends.</summary>
    [Fact]
    public async Task AddressWait()
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Web", VmState.Running);
        cli.Host.Guest.Addresses.Enqueue([]);
        cli.Host.Guest.Addresses.Enqueue(["169.254.3.4"]);
        cli.Host.Guest.Addresses.Enqueue(["10.0.0.5"]);
        Assert.Equal(ExitCodes.Success, await cli.RunAsync("getGuestIPAddress", "Web", "-wait"));
        Assert.Equal("10.0.0.5\n", cli.Out);

        cli.Host.Guest.Addresses.Clear();
        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("--timeout", "1", "getGuestIPAddress", "Web", "-wait"));
    }

    /// <summary>captureScreen asks for the display size and writes a correct PNG file.</summary>
    [Fact]
    public async Task CaptureScreenWritesPng()
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Web", VmState.Running);
        cli.Host.Guest.DisplaySize = (3, 1);

        // Red, green and white in RGB 565, little-endian.
        cli.Host.Picture = new VmThumbnail(3, 1, [0x00, 0xF8, 0xE0, 0x07, 0xFF, 0xFF]);
        Assert.Equal(ExitCodes.Success, await cli.RunAsync("captureScreen", "Web", FilePath("a.png")));
        Assert.Equal(["Picture 3x1"], cli.Host.Log);

        byte[] png = await File.ReadAllBytesAsync(FilePath("a.png"), TestContext.Current.CancellationToken);
        Assert.Equal([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], png[..8]);
        Assert.Equal(3, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)));
        Assert.Equal(1, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));

        // The IDAT data starts after the signature, the IHDR chunk (25 bytes) and its own length and type.
        using var zlib = new ZLibStream(new MemoryStream(png, 41, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))), CompressionMode.Decompress);
        var pixels = new byte[10];
        zlib.ReadExactly(pixels);
        Assert.Equal([0, 255, 0, 0, 0, 255, 0, 255, 255, 255], pixels);

        // The CRC of an empty IEND chunk is a known value.
        Assert.Equal([0xAE, 0x42, 0x60, 0x82], png[^4..]);
    }

    /// <summary>captureScreen fails when there is no picture or the file cannot be written.</summary>
    [Fact]
    public async Task CaptureScreenFailures()
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Web", VmState.Running);
        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("captureScreen", "Web", FilePath("a.png")));
        Assert.Equal(["Picture 1024x768"], cli.Host.Log);
        Assert.False(File.Exists(FilePath("a.png")));

        cli.Host.Picture = new VmThumbnail(1, 1, [0, 0]);
        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("captureScreen", "Web", FilePath("none/a.png")));
        Assert.StartsWith("Error: ", cli.Error);
    }
}
