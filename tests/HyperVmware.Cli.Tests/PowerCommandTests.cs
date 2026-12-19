using HyperVmware.Cli.Core;
using HyperVmware.Models;

namespace HyperVmware.Cli.Tests;

/// <summary>
/// Tests for the power commands: start, stop, reset, suspend, pause and unpause.
/// </summary>
public sealed class PowerCommandTests
{
    /// <summary>start powers on a virtual machine that is off, found by name without regard to case.</summary>
    [Fact]
    public async Task StartPowersOnByName()
    {
        var cli = new CliHarness();
        string id = cli.Host.AddVm("Ubuntu Server", VmState.Off);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("start", "ubuntu server"));
        Assert.Equal(VmState.Running, cli.Host.StateOf(id));
        Assert.Equal([$"PowerOn {id}"], cli.Host.Log);
        Assert.Equal(string.Empty, cli.Out);
    }

    /// <summary>start accepts the GUID, in any form that Guid.Parse accepts, and the gui and nogui keywords.</summary>
    [Theory]
    [InlineData("gui")]
    [InlineData("nogui")]
    [InlineData("NOGUI")]
    public async Task StartAcceptsGuidAndKeyword(string keyword)
    {
        var cli = new CliHarness();
        string id = cli.Host.AddVm("Windows 11", VmState.Saved);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("start", "{" + id.ToLowerInvariant() + "}", keyword));
        Assert.Equal(VmState.Running, cli.Host.StateOf(id));
    }

    /// <summary>stop shuts down the guest by default and waits until the virtual machine is off.</summary>
    [Fact]
    public async Task StopIsSoftByDefaultAndWaits()
    {
        var cli = new CliHarness();
        string id = cli.Host.AddVm("Web", VmState.Running);
        cli.Host.ShutDownReads = 3;

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("stop", "Web"));
        Assert.Equal([$"ShutDown {id}"], cli.Host.Log);
        Assert.Equal(VmState.Off, cli.Host.StateOf(id));
    }

    /// <summary>stop hard turns the virtual machine off.</summary>
    [Fact]
    public async Task StopHardPowersOff()
    {
        var cli = new CliHarness();
        string id = cli.Host.AddVm("Web", VmState.Paused);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("stop", "Web", "hard"));
        Assert.Equal([$"PowerOff {id}"], cli.Host.Log);
    }

    /// <summary>With --timeout 0, stop does not wait for the guest to turn off.</summary>
    [Fact]
    public async Task ZeroTimeoutDoesNotWait()
    {
        var cli = new CliHarness();
        string id = cli.Host.AddVm("Web", VmState.Running);
        cli.Host.GuestIgnoresShutDown = true;

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("--timeout", "0", "stop", "Web"));
        Assert.Equal(VmState.ShuttingDown, cli.Host.StateOf(id));
    }

    /// <summary>When the guest does not stop in time, stop fails with a message that gives the state.</summary>
    [Fact]
    public async Task StopFailsAfterTimeout()
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Web", VmState.Running);
        cli.Host.GuestIgnoresShutDown = true;

        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("--timeout", "1", "stop", "Web"));
        Assert.Contains("shuttingDown", cli.Error);
        Assert.StartsWith("Error: ", cli.Error);
    }

    /// <summary>reset soft shuts down the guest, waits until it is off, then powers it on.</summary>
    [Fact]
    public async Task SoftResetShutsDownThenStarts()
    {
        var cli = new CliHarness();
        string id = cli.Host.AddVm("Db", VmState.Running);
        cli.Host.ShutDownReads = 2;

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("reset", "Db", "soft"));
        Assert.Equal([$"ShutDown {id}", $"PowerOn {id}"], cli.Host.Log);
        Assert.Equal(VmState.Running, cli.Host.StateOf(id));
    }

    /// <summary>reset hard does a Hyper-V reset.</summary>
    [Fact]
    public async Task HardResetResets()
    {
        var cli = new CliHarness();
        string id = cli.Host.AddVm("Db", VmState.Running);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("reset", "Db", "hard"));
        Assert.Equal([$"Reset {id}"], cli.Host.Log);
    }

    /// <summary>suspend, pause and unpause do the Hyper-V save, pause and resume.</summary>
    [Fact]
    public async Task SuspendPauseUnpause()
    {
        var cli = new CliHarness();
        string id = cli.Host.AddVm("Db", VmState.Running);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("pause", "Db"));
        Assert.Equal(VmState.Paused, cli.Host.StateOf(id));
        Assert.Equal(ExitCodes.Success, await cli.RunAsync("unpause", "Db"));
        Assert.Equal(VmState.Running, cli.Host.StateOf(id));
        Assert.Equal(ExitCodes.Success, await cli.RunAsync("suspend", "Db", "hard"));
        Assert.Equal(VmState.Saved, cli.Host.StateOf(id));
    }

    /// <summary>unpause refuses a virtual machine that is not paused, also when the host would start it.</summary>
    [Fact]
    public async Task UnpauseNeedsPaused()
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Db", VmState.Off);

        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("unpause", "Db"));
        Assert.Contains("paused", cli.Error);
        Assert.Empty(cli.Host.Log);
    }

    /// <summary>A power operation that the state does not allow fails before the host gets a request.</summary>
    [Theory]
    [InlineData("start", VmState.Running)]
    [InlineData("stop", VmState.Off)]
    [InlineData("reset", VmState.Saved)]
    [InlineData("pause", VmState.Off)]
    [InlineData("suspend", VmState.Off)]
    public async Task RefusesWrongState(string command, VmState state)
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Db", state);

        Assert.Equal(ExitCodes.Failure, await cli.RunAsync(command, "Db"));
        Assert.Contains("because it is", cli.Error);
        Assert.Empty(cli.Host.Log);
    }

    /// <summary>A keyword that the command does not accept is a usage error.</summary>
    [Fact]
    public async Task UnknownKeywordIsUsageError()
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Db", VmState.Running);

        Assert.Equal(ExitCodes.Usage, await cli.RunAsync("stop", "Db", "gentle"));
        Assert.Contains("Usage: hvrun stop VM [soft|hard]", cli.Error);
    }
}
