using HyperVmware.Cli.Core;
using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.Sharing;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// The <c>copyFileFromHostToGuest</c> command: copies one file from this computer to the guest and replaces an existing file.
/// It uses the Guest Service Interface of Hyper-V, so it does not need a guest account and also works for Linux guests.
/// </summary>
public sealed class CopyFileFromHostToGuestCommand : VmCommandBase
{
    /// <inheritdoc />
    public override string Name => "copyFileFromHostToGuest";

    /// <inheritdoc />
    public override string Syntax => "VM HOSTFILE GUESTFILE";

    /// <inheritdoc />
    public override string Summary => "Copies a file from this computer to the guest.";

    /// <inheritdoc />
    protected override int MinParameters => 3;

    /// <inheritdoc />
    protected override async Task ExecuteOnVmAsync(CliContext context, VirtualMachine vm, IReadOnlyList<string> parameters)
    {
        RequireState(vm, VmState.Running);
        var source = new FileInfo(parameters[0]);
        if (!source.Exists)
        {
            throw new CliException($"The file \"{source.FullName}\" does not exist on this computer.");
        }

        var item = new FileCopyItem(source.FullName, parameters[1], source.Length, Overwrite: true);
        GuestCopyResult result = await context.Services.GuestFiles.CopyToGuestAsync(vm.Id, [item], null, context.CancellationToken);
        if (result.Failures.Count > 0)
        {
            throw new CliException(result.Failures[0]);
        }
    }
}
