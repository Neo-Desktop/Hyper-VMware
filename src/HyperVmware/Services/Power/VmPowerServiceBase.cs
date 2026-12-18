using HyperVmware.Models;

namespace HyperVmware.Services.Power;

/// <summary>
/// The base class of the power services. It checks the arguments, gives the same error messages
/// for all hosts and changes unexpected errors to <see cref="HyperVServiceException"/>.
/// A subclass does only the hypervisor work in <see cref="ChangeStateCoreAsync"/>.
/// </summary>
public abstract class VmPowerServiceBase : IVmPowerService
{
    /// <inheritdoc />
    public Task ChangeStateAsync(string vmId, VmPowerAction action, CancellationToken cancellationToken = default)
    {
        string vm = ServiceGuard.RequireGuid(vmId, "virtual machine");
        if (!Enum.IsDefined(action))
        {
            throw new ArgumentOutOfRangeException(nameof(action), action, "The power operation is not known.");
        }

        return ServiceGuard.RunAsync(
            () => ChangeStateCoreAsync(vm, action, cancellationToken),
            $"{VmPowerRules.Verb(action)} the virtual machine");
    }

    /// <summary>Does the power operation. The arguments are correct.</summary>
    /// <param name="vmId">The virtual machine GUID, in upper case.</param>
    /// <param name="action">The operation.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the host accepted the operation.</returns>
    protected abstract Task ChangeStateCoreAsync(string vmId, VmPowerAction action, CancellationToken cancellationToken);
}
