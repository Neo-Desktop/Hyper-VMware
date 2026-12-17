using System.Windows.Input;
using HyperVmware.Services;

namespace HyperVmware.ViewModels;

/// <summary>
/// The "VM > Install Guest Additions" command. It puts the Hyper-VMware Guest Additions CD
/// into the DVD drive of the selected virtual machine.
/// </summary>
public sealed class GuestAdditionsViewModel : ObservableObject
{
    private const string Title = "Install Guest Additions";

    private readonly MainViewModel _main;
    private readonly ConnectionScoped<IGuestAdditionsService> _services;
    private readonly IUserPrompt _prompt;
    private bool _isBusy;

    /// <summary>
    /// Makes the view model.
    /// </summary>
    /// <param name="main">The main view model. It gives the connection and the selected virtual machine.</param>
    /// <param name="serviceFactory">Makes a service for a host connection.</param>
    /// <param name="prompt">Shows questions and results to the user.</param>
    public GuestAdditionsViewModel(
        MainViewModel main, Func<HostConnection, IGuestAdditionsService> serviceFactory, IUserPrompt prompt)
    {
        _main = main;
        _services = new ConnectionScoped<IGuestAdditionsService>(serviceFactory);
        _prompt = prompt;
        InstallCommand = new RelayCommand(
            async p => await InstallAsync(_main.ResolveTarget(p)),
            p => !IsBusy && _main.Connection is not null && _main.ResolveTarget(p) is not null);
    }

    /// <summary>
    /// Puts the Guest Additions CD into the virtual machine in the command parameter. Without a
    /// parameter, the command uses the open virtual machine tab, then the selected virtual machine.
    /// </summary>
    public RelayCommand InstallCommand { get; }

    /// <summary>True while the command runs.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    /// <summary>
    /// Puts the Guest Additions CD into a virtual machine and tells the user the next steps.
    /// When the DVD drive has a different disc, the user must agree to replace it.
    /// </summary>
    /// <param name="vm">The virtual machine. The method does nothing when it is null.</param>
    /// <returns>A task that completes when the operation and the messages are done.</returns>
    public async Task InstallAsync(VmItemViewModel? vm)
    {
        // Use the host of the virtual machine, so that the command works for each host in the library.
        HostConnection? connection = _main.ConnectionFor(vm);
        if (vm is null || connection is null || IsBusy)
        {
            return;
        }

        IGuestAdditionsService service = _services.Get(connection);
        IsBusy = true;
        try
        {
            string? current = await service.GetInsertedMediaAsync(vm.Id);
            if (current is not null
                && !GuestAdditionsServiceBase.IsGuestAdditionsMedia(current)
                && !_prompt.Confirm(Title, $"The DVD drive of \"{vm.Name}\" contains this disc:\n{current}\n\nReplace it with the Hyper-VMware Guest Additions CD?"))
            {
                return;
            }

            GuestAdditionsResult result = await service.InsertAsync(vm.Id);
            _prompt.Inform(Title, BuildDoneMessage(vm.Name, result));
        }
        catch (HyperVServiceException ex)
        {
            _prompt.ShowError(Title, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Makes the text that tells the user how to run the installer in the guest.
    /// </summary>
    /// <param name="vmName">The virtual machine name.</param>
    /// <param name="result">The result of the insert operation.</param>
    /// <returns>The message text.</returns>
    public static string BuildDoneMessage(string vmName, GuestAdditionsResult result)
    {
        string drive = result.DriveAdded ? "a new DVD drive" : "the DVD drive";
        return $"The Hyper-VMware Guest Additions CD is in {drive} of \"{vmName}\".\n\n"
            + "In the guest:\n"
            + "  Windows: open the CD and run setup.cmd.\n"
            + "  Linux, FreeBSD, Solaris: mount the CD and run \"sudo sh install.sh\" from it.\n\n"
            + $"Image on the host: {result.HostIsoPath}";
    }
}
