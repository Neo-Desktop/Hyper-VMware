using HyperVmware.Cli.Core;
using HyperVmware.Models;
using HyperVmware.Usb.Guest;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// The <c>copyFileFromGuestToHost</c> command: copies one file from a Windows guest to this computer and replaces an existing file.
/// </summary>
public sealed class CopyFileFromGuestToHostCommand : GuestAccountCommandBase
{
    /// <inheritdoc />
    public override string Name => "copyFileFromGuestToHost";

    /// <inheritdoc />
    public override string Syntax => "VM GUESTFILE HOSTFILE";

    /// <inheritdoc />
    public override string Summary => "Copies a file from a Windows guest to this computer. Needs -gu and -gp.";

    /// <inheritdoc />
    protected override int MinParameters => 3;

    /// <inheritdoc />
    protected override Task ExecuteInGuestAsync(
        CliContext context, VirtualMachine vm, GuestCredential credential, IReadOnlyList<string> parameters)
    {
        string target = Path.GetFullPath(parameters[1]);
        if (Directory.Exists(target))
        {
            throw new CliException($"\"{target}\" is a folder. Give the full name of the new file.");
        }

        if (!Directory.Exists(Path.GetDirectoryName(target)))
        {
            throw new CliException($"The folder of \"{target}\" does not exist on this computer.");
        }

        return context.Services.GuestSessions.CopyFromGuestAsync(vm.Id, credential, parameters[0], target, context.CancellationToken);
    }
}
