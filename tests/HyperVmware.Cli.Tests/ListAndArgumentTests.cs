using HyperVmware.Cli.Core;
using HyperVmware.Models;

namespace HyperVmware.Cli.Tests;

/// <summary>
/// Tests for list, listAll, getState, help and the host flags.
/// </summary>
public sealed class ListAndArgumentTests
{
    /// <summary>list writes only the running virtual machines, as vmrun does. Paused counts as running.</summary>
    [Fact]
    public async Task ListRunning()
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Alpha", VmState.Running);
        cli.Host.AddVm("Bravo", VmState.Off);
        cli.Host.AddVm("Charlie", VmState.Paused);
        cli.Host.AddVm("Delta", VmState.Saved);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("LIST"));
        Assert.Equal("Total running VMs: 2\nAlpha\nCharlie\n", cli.Out);
    }

    /// <summary>listAll writes the GUID, the state and the name of each virtual machine, with tabs between them.</summary>
    [Fact]
    public async Task ListAll()
    {
        var cli = new CliHarness();
        string a = cli.Host.AddVm("Alpha", VmState.Running);
        string b = cli.Host.AddVm("Bravo Two", VmState.Saved);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("listAll"));
        Assert.Equal($"Total VMs: 2\n{a}\tpoweredOn\tAlpha\n{b}\tsuspended\tBravo Two\n", cli.Out);
    }

    /// <summary>getState writes one word.</summary>
    [Theory]
    [InlineData(VmState.Running, "poweredOn")]
    [InlineData(VmState.Off, "poweredOff")]
    [InlineData(VmState.Saved, "suspended")]
    [InlineData(VmState.Paused, "paused")]
    [InlineData(VmState.Starting, "starting")]
    public async Task GetState(VmState state, string word)
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Alpha", state);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("getState", "Alpha"));
        Assert.Equal(word + "\n", cli.Out);
    }

    /// <summary>The host flags go into the connection. -u without -p reads the password variable.</summary>
    [Fact]
    public async Task HostFlags()
    {
        var cli = new CliHarness();
        cli.SetEnvironment(CliArguments.PasswordVariable, "secret");

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("-T", "hyperv", "-h", "hv01", "-u", @"LAB\admin", "list"));
        Assert.Equal(new Services.HostConnection("hv01", @"LAB\admin", "secret"), cli.Host.Connection);
    }

    /// <summary>-p wins over the password variable. No -h connects to this computer.</summary>
    [Fact]
    public async Task PasswordFlagWins()
    {
        var cli = new CliHarness();
        cli.SetEnvironment(CliArguments.PasswordVariable, "env");

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("-u", "admin", "-p", "flag", "list"));
        Assert.Equal("flag", cli.Host.Connection!.Password);
        Assert.True(cli.Host.Connection.IsLocal);
    }

    /// <summary>Bad command lines are usage errors (exit code 2), and the host is not contacted.</summary>
    [Theory]
    [InlineData("-T", "ws", "list")]
    [InlineData("-x", "1", "list")]
    [InlineData("-h")]
    [InlineData("--timeout", "-5", "list")]
    [InlineData("--timeout", "abc", "list")]
    [InlineData("frobnicate")]
    [InlineData("start")]
    [InlineData("list", "extra")]
    public async Task UsageErrors(params string[] args)
    {
        var cli = new CliHarness();

        Assert.Equal(ExitCodes.Usage, await cli.RunAsync(args));
        Assert.StartsWith("Error: ", cli.Error);
    }

    /// <summary>help lists all commands. An empty command line also writes the help, with exit code 2.</summary>
    [Fact]
    public async Task Help()
    {
        var cli = new CliHarness();

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("help"));
        foreach (string name in new[] { "start", "stop", "reset", "suspend", "pause", "unpause", "list", "listAll", "getState", "listSnapshots", "snapshot", "deleteSnapshot", "revertToSnapshot" })
        {
            Assert.Contains($"hvrun {name}", cli.Out);
        }

        Assert.Equal(ExitCodes.Usage, await cli.RunAsync());
        Assert.Contains("Commands:", cli.Out);
    }

    /// <summary>help with a command writes the usage of that command.</summary>
    [Fact]
    public async Task HelpForCommand()
    {
        var cli = new CliHarness();

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("--help", "deletesnapshot"));
        Assert.StartsWith("Usage: hvrun deleteSnapshot VM SNAPSHOT [andDeleteChildren]\n", cli.Out);
    }
}
