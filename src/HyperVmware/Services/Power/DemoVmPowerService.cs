using HyperVmware.Models;
using HyperVmware.Services.Replication;

namespace HyperVmware.Services.Power;

/// <summary>
/// The power service for demo mode (--demo). It does not use Hyper-V: it waits a short time and
/// sets the new state in <see cref="DemoHyperVService"/>, so that the next refresh shows it.
/// </summary>
public sealed class DemoVmPowerService : VmPowerServiceBase
{
    private readonly TimeSpan _delay;
    private readonly HostConnection? _host;

    /// <summary>
    /// Makes the demo service.
    /// </summary>
    /// <param name="delay">The time that an operation takes. Null for a half second.</param>
    /// <param name="host">The host. The demo replication copies of a virtual machine have the same GUID on two hosts,
    /// so the host tells which copy changes. Null for the sample virtual machines only.</param>
    public DemoVmPowerService(TimeSpan? delay = null, HostConnection? host = null)
    {
        _delay = delay ?? TimeSpan.FromMilliseconds(500);
        _host = host;
    }

    /// <inheritdoc />
    protected override async Task ChangeStateCoreAsync(string vmId, VmPowerAction action, CancellationToken cancellationToken)
    {
        await Task.Delay(_delay, cancellationToken);
        VmState state = VmPowerRules.ResultState(action);
        if (_host is null || !DemoReplicaWorld.Shared.TrySetPowerState(_host.DisplayName, vmId, state))
        {
            DemoHyperVService.SetState(vmId, state);
        }
    }
}
