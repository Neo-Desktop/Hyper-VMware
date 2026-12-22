using HyperVmware.Cli.Commands;

namespace HyperVmware.Cli.Core;

/// <summary>
/// Writes the help text of hvrun.
/// </summary>
public static class HelpText
{
    /// <summary>
    /// Writes the general help, or the help of one command.
    /// </summary>
    /// <param name="writer">The output.</param>
    /// <param name="command">The command to explain, or null for the general help.</param>
    public static void Write(TextWriter writer, string? command)
    {
        if (command is not null && CommandCatalog.Find(command) is { } found)
        {
            writer.WriteLine($"Usage: {found.Usage}");
            writer.WriteLine();
            writer.WriteLine(found.Summary);
            writer.WriteLine();
            writer.WriteLine("VM is the name or the GUID of the virtual machine.");
            return;
        }

        writer.WriteLine("hvrun: control Hyper-V virtual machines from scripts, with the commands of vmrun.");
        writer.WriteLine();
        writer.WriteLine("Usage: hvrun [-h HOST] [-u USER] [-p PASSWORD] [-gu USER] [-gp PASSWORD] [--timeout SECONDS] COMMAND [PARAMETERS]");
        writer.WriteLine();
        writer.WriteLine("Flags:");
        writer.WriteLine("  -h HOST            The Hyper-V host. The default is this computer.");
        writer.WriteLine("  -u USER            The user name for a remote host.");
        writer.WriteLine($"  -p PASSWORD        The password. Without -p, hvrun uses the {CliArguments.PasswordVariable} environment variable.");
        writer.WriteLine("  -gu USER           The user name of an account in the guest, for the commands that need one.");
        writer.WriteLine($"  -gp PASSWORD       The password of the guest account. Without -gp, hvrun uses the {CliArguments.GuestPasswordVariable} environment variable.");
        writer.WriteLine("  -T hyperv          Accepted for vmrun scripts. Hyper-V is the only host type.");
        writer.WriteLine("  --timeout SECONDS  The maximum time to wait for a power state or a guest IP address. The default is 300. 0 does not wait.");
        writer.WriteLine();
        writer.WriteLine("Commands:");
        int width = CommandCatalog.All.Max(c => c.Usage.Length) + 2;
        foreach (CliCommand c in CommandCatalog.All)
        {
            writer.WriteLine($"  {c.Usage.PadRight(width)}{c.Summary}");
        }

        writer.WriteLine();
        writer.WriteLine("VM is the name or the GUID of the virtual machine. SNAPSHOT is a name, a path such as Base/Updates, or a GUID.");
        writer.WriteLine("Exit codes: 0 when the command is done, 1 when it fails, 2 when the command line is not correct.");
    }
}
