using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.Services.Power;
using HyperVmware.ViewModels;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the power operations: the rules for each state, the service base class and the demo service.
/// </summary>
public sealed class PowerTests
{
    /// <summary>
    /// Each state accepts only the operations that Hyper-V accepts in it. A powered off virtual machine can power on.
    /// </summary>
    /// <param name="state">The power state.</param>
    /// <param name="action">The operation.</param>
    /// <param name="expected">True when the operation is accepted.</param>
    [Theory]
    [InlineData(VmState.Off, VmPowerAction.PowerOn, true)]
    [InlineData(VmState.Off, VmPowerAction.ShutDown, false)]
    [InlineData(VmState.Off, VmPowerAction.Suspend, false)]
    [InlineData(VmState.Off, VmPowerAction.PowerOff, false)]
    [InlineData(VmState.Off, VmPowerAction.Reset, false)]
    [InlineData(VmState.Running, VmPowerAction.PowerOn, false)]
    [InlineData(VmState.Running, VmPowerAction.ShutDown, true)]
    [InlineData(VmState.Running, VmPowerAction.Suspend, true)]
    [InlineData(VmState.Running, VmPowerAction.PowerOff, true)]
    [InlineData(VmState.Running, VmPowerAction.Reset, true)]
    [InlineData(VmState.Saved, VmPowerAction.PowerOn, true)]
    [InlineData(VmState.Saved, VmPowerAction.PowerOff, false)]
    [InlineData(VmState.Paused, VmPowerAction.PowerOn, true)]
    [InlineData(VmState.Paused, VmPowerAction.Suspend, true)]
    [InlineData(VmState.Paused, VmPowerAction.PowerOff, true)]
    [InlineData(VmState.Starting, VmPowerAction.PowerOn, false)]
    [InlineData(VmState.Saving, VmPowerAction.PowerOff, false)]
    [InlineData(VmState.Unknown, VmPowerAction.PowerOn, false)]
    [InlineData(VmState.Running, VmPowerAction.Pause, true)]
    [InlineData(VmState.Off, VmPowerAction.Pause, false)]
    [InlineData(VmState.Saved, VmPowerAction.Pause, false)]
    [InlineData(VmState.Paused, VmPowerAction.Pause, false)]
    [InlineData(VmState.Pausing, VmPowerAction.Pause, false)]
    public void RulesFollowTheState(VmState state, VmPowerAction action, bool expected)
    {
        Assert.Equal(expected, VmPowerRules.IsAllowed(state, action));
    }

    /// <summary>
    /// The power link shuts down a running virtual machine and powers on all others, and its operation is always allowed in a stable state.
    /// </summary>
    /// <param name="state">The power state.</param>
    /// <param name="expected">The main operation.</param>
    [Theory]
    [InlineData(VmState.Running, VmPowerAction.ShutDown)]
    [InlineData(VmState.Off, VmPowerAction.PowerOn)]
    [InlineData(VmState.Saved, VmPowerAction.PowerOn)]
    [InlineData(VmState.Paused, VmPowerAction.PowerOn)]
    public void PrimaryActionMatchesTheLink(VmState state, VmPowerAction expected)
    {
        Assert.Equal(expected, VmPowerRules.PrimaryAction(state));
        Assert.True(VmPowerRules.IsAllowed(state, expected));

        var vm = new VmItemViewModel(new VirtualMachine { Id = Guid.NewGuid().ToString(), Name = "Test", State = state });
        Assert.Equal(expected, vm.PowerAction);
    }

    /// <summary>
    /// Pause keeps the memory of the virtual machine, so it ends in the paused state and needs no confirmation.
    /// </summary>
    [Fact]
    public void PauseEndsPausedWithoutConfirmation()
    {
        Assert.Equal(VmState.Paused, VmPowerRules.ResultState(VmPowerAction.Pause));
        Assert.Equal("pause", VmPowerRules.Verb(VmPowerAction.Pause));
        Assert.False(VmPowerRules.NeedsConfirmation(VmPowerAction.Pause));
    }

    /// <summary>
    /// In demo mode, pause changes a running virtual machine to paused, and power on resumes it.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task DemoPauseAndResume()
    {
        var hyperV = new DemoHyperVService(new HostConnection("demo-pause-test"));
        VirtualMachine target = (await hyperV.GetVirtualMachinesAsync()).First(v => v.State == VmState.Running);
        var power = new DemoVmPowerService(TimeSpan.Zero);

        await power.ChangeStateAsync(target.Id, VmPowerAction.Pause);
        Assert.Equal(VmState.Paused, (await hyperV.GetVirtualMachinesAsync()).Single(v => v.Id == target.Id).State);

        await power.ChangeStateAsync(target.Id, VmPowerAction.PowerOn);
        Assert.Equal(VmState.Running, (await hyperV.GetVirtualMachinesAsync()).Single(v => v.Id == target.Id).State);
    }

    /// <summary>
    /// Only the operations that skip the guest shut down ask the user first.
    /// </summary>
    [Fact]
    public void OnlyHardOperationsNeedConfirmation()
    {
        var confirmed = Enum.GetValues<VmPowerAction>().Where(VmPowerRules.NeedsConfirmation).ToArray();
        Assert.Equal(new[] { VmPowerAction.PowerOff, VmPowerAction.Reset }, confirmed);
    }

    /// <summary>
    /// The base class refuses a value that is not a GUID and gives the GUID in upper case to the subclass.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task BaseChecksTheVmId()
    {
        var service = new RecordingPowerService();
        var error = await Assert.ThrowsAsync<HyperVServiceException>(() => service.ChangeStateAsync("not a guid", VmPowerAction.PowerOn));
        Assert.Equal("Select a virtual machine.", error.Message);
        Assert.Null(service.LastVmId);

        string id = Guid.NewGuid().ToString();
        await service.ChangeStateAsync(id, VmPowerAction.Suspend);
        Assert.Equal(id.ToUpperInvariant(), service.LastVmId);
        Assert.Equal(VmPowerAction.Suspend, service.LastAction);
    }

    /// <summary>
    /// The base class changes an unexpected error to a message that names the operation.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task BaseWrapsUnexpectedErrors()
    {
        var service = new RecordingPowerService { Failure = new InvalidOperationException("Access denied") };
        var error = await Assert.ThrowsAsync<HyperVServiceException>(
            () => service.ChangeStateAsync(Guid.NewGuid().ToString(), VmPowerAction.PowerOn));
        Assert.Equal("Cannot power on the virtual machine: Access denied", error.Message);
    }

    /// <summary>
    /// In demo mode, power on changes the sample state, so that the next read shows the virtual machine as running.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task DemoPowerOnChangesTheState()
    {
        var hyperV = new DemoHyperVService(new HostConnection("demo-power-test"));
        VirtualMachine target = (await hyperV.GetVirtualMachinesAsync()).First(v => v.State == VmState.Off);

        await new DemoVmPowerService(TimeSpan.Zero).ChangeStateAsync(target.Id, VmPowerAction.PowerOn);
        Assert.Equal(VmState.Running, (await hyperV.GetVirtualMachinesAsync()).Single(v => v.Id == target.Id).State);

        await new DemoVmPowerService(TimeSpan.Zero).ChangeStateAsync(target.Id, VmPowerAction.PowerOff);
        Assert.Equal(VmState.Off, (await hyperV.GetVirtualMachinesAsync()).Single(v => v.Id == target.Id).State);
    }

    /// <summary>
    /// A power service that keeps the last request, or throws an error, in place of a host.
    /// </summary>
    private sealed class RecordingPowerService : VmPowerServiceBase
    {
        /// <summary>The error to throw, or null to accept the request.</summary>
        public Exception? Failure { get; init; }

        /// <summary>The virtual machine GUID of the last request.</summary>
        public string? LastVmId { get; private set; }

        /// <summary>The operation of the last request.</summary>
        public VmPowerAction? LastAction { get; private set; }

        /// <summary>
        /// Keeps the request, or throws <see cref="Failure"/>.
        /// </summary>
        /// <param name="vmId">The virtual machine GUID.</param>
        /// <param name="action">The operation.</param>
        /// <param name="cancellationToken">Not used.</param>
        /// <returns>A completed task.</returns>
        protected override Task ChangeStateCoreAsync(string vmId, VmPowerAction action, CancellationToken cancellationToken)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            LastVmId = vmId;
            LastAction = action;
            return Task.CompletedTask;
        }
    }
}
