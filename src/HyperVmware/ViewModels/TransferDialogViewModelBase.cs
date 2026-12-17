using HyperVmware.Services;

namespace HyperVmware.ViewModels;

/// <summary>
/// The base class of the Export and Import dialog view models. It gives the transfer service to the subclass.
/// <see cref="OperationDialogViewModelBase"/> runs the operation, shows the progress and the errors, and lets the user stop it.
/// </summary>
public abstract class TransferDialogViewModelBase : OperationDialogViewModelBase
{
    /// <summary>
    /// Makes the base view model.
    /// </summary>
    /// <param name="service">The service that does the export or the import.</param>
    protected TransferDialogViewModelBase(IVmTransferService service)
    {
        Service = service;
    }

    /// <summary>The service that does the export or the import.</summary>
    protected IVmTransferService Service { get; }
}
