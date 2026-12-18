using HyperVmware.Models;

namespace HyperVmware.Services.Power;

/// <summary>
/// The power service for demo mode (--demo). It does not use Hyper-V: it waits a short time and
/// sets the new state in <see cref="DemoHyperVService"/>, so that the next refresh shows it.
/// </summary>
public sealed class DemoVmPowerService : VmPowerServiceBase
{
    private readonly TimeSpan _delay;

    /// <summary>
    /// Makes the demo service.
    /// </summary>
    /// <param name="delay">The time that an operation takes. Null for a half second.</param>
    public DemoVmPowerService(TimeSpan? delay = null)
    {
        _delay = delay ?? TimeSpan.FromMilliseconds(500);
    }

    /// <inheritdoc />
    protected override async Task ChangeStateCoreAsync(string vmId, VmPowerAction action, CancellationToken cancellationToken)
    {
        await Task.Delay(_delay, cancellationToken);
        DemoHyperVService.SetState(vmId, VmPowerRules.ResultState(action));
    }
}
