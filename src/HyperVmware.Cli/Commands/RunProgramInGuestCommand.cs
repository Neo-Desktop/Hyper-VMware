using HyperVmware.Cli.Core;
using HyperVmware.Cli.Guest;
using HyperVmware.Models;
using HyperVmware.Usb.Guest;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// The <c>runProgramInGuest</c> command: runs a program in a Windows guest and writes its output.
/// All the parameters after the program path go to the program.
/// </summary>
public sealed class RunProgramInGuestCommand : GuestAccountCommandBase
{
    private const string NoWaitOption = "-noWait";

    /// <summary>The vmrun options that show the program on the guest desktop. PowerShell Direct has no desktop.</summary>
    private static readonly string[] DesktopOptions = ["-activeWindow", "-interactive"];

    /// <inheritdoc />
    public override string Name => "runProgramInGuest";

    /// <inheritdoc />
    public override string Syntax => "VM [-noWait] PROGRAM [ARGUMENTS]";

    /// <inheritdoc />
    public override string Summary => "Runs a program in a Windows guest and writes its output. Needs -gu and -gp. With -noWait, does not wait for its end.";

    /// <inheritdoc />
    protected override int MinParameters => 2;

    /// <inheritdoc />
    protected override int MaxParameters => int.MaxValue;

    /// <inheritdoc />
    protected override async Task ExecuteInGuestAsync(
        CliContext context, VirtualMachine vm, GuestCredential credential, IReadOnlyList<string> parameters)
    {
        bool wait = true;
        int first = 0;
        for (; first < parameters.Count && parameters[first].StartsWith('-'); first++)
        {
            string option = parameters[first];
            if (DesktopOptions.Contains(option, StringComparer.OrdinalIgnoreCase))
            {
                throw CliException.Usage(
                    $"The command {Name} does not support {option}. hvrun runs the program without a window on the guest desktop.");
            }

            if (!option.Equals(NoWaitOption, StringComparison.OrdinalIgnoreCase))
            {
                throw CliException.Usage($"The command {Name} does not accept \"{option}\". Usage: {Usage}");
            }

            wait = false;
        }

        if (first == parameters.Count)
        {
            throw CliException.Usage($"The command {Name} needs the path of a program. Usage: {Usage}");
        }

        var program = new GuestProgram(parameters[first], parameters.Skip(first + 1).ToArray(), wait);
        GuestProgramResult result = await context.Services.GuestSessions.RunProgramAsync(
            vm.Id, credential, program, context.CancellationToken);
        context.Out.Write(result.Output);
        context.Error.Write(result.Error);
        if (result.ExitCode != 0)
        {
            throw new CliException($"Guest program exited with non-zero exit code: {result.ExitCode}");
        }
    }
}
