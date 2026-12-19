using HyperVmware.Manage;

namespace HyperVmware.Services.Manage;

/// <summary>
/// The rename and delete service for demo mode (--demo). It does not use Hyper-V: it waits a short time and
/// changes the sample list in <see cref="DemoHyperVService"/>, so that the next refresh shows the change.
/// </summary>
public sealed class DemoVmManageService : VmManageServiceBase
{
    private readonly TimeSpan _delay;

    /// <summary>
    /// Makes the demo service.
    /// </summary>
    /// <param name="delay">The time that an operation takes. Null for a half second.</param>
    public DemoVmManageService(TimeSpan? delay = null)
    {
        _delay = delay ?? TimeSpan.FromMilliseconds(500);
    }

    /// <inheritdoc />
    protected override async Task RenameCoreAsync(string vmId, string name, CancellationToken cancellationToken)
    {
        await Task.Delay(_delay, cancellationToken);
        DemoHyperVService.RenameMachine(vmId, name);
    }

    /// <inheritdoc />
    protected override async Task<VmDeleteResult> DeleteCoreAsync(string vmId, CancellationToken cancellationToken)
    {
        await Task.Delay(_delay, cancellationToken);
        DemoHyperVService.RemoveMachine(vmId);
        return VmDeleteResult.Empty;
    }

    /// <inheritdoc />
    protected override async Task<string> UpgradeCoreAsync(string vmId, CancellationToken cancellationToken)
    {
        await Task.Delay(_delay, cancellationToken);
        DemoHyperVService.UpgradeMachine(vmId);
        return DemoHyperVService.LatestConfigurationVersion;
    }
}
