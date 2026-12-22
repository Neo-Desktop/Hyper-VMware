using System.Diagnostics;
using HyperVmware.Cli.Core;
using HyperVmware.Models;
using HyperVmware.Performance;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// The <c>getGuestIPAddress</c> command: writes one IP address of the guest. An IPv4 address comes before an IPv6 address.
/// With <c>-wait</c>, the command waits until the guest has an address.
/// </summary>
/// <remarks>
/// A guest gives itself an address that starts with 169.254 while it has no answer from a DHCP server.
/// Such an address comes last, and <c>-wait</c> does not accept it.
/// </remarks>
public sealed class GetGuestIpAddressCommand : VmCommandBase
{
    private const string SelfAssignedPrefix = "169.254.";

    /// <inheritdoc />
    public override string Name => "getGuestIPAddress";

    /// <inheritdoc />
    public override string Syntax => "VM [-wait]";

    /// <inheritdoc />
    public override string Summary => "Writes the IP address of the guest. With -wait, waits until the guest has an address.";

    /// <inheritdoc />
    protected override int MaxParameters => 2;

    /// <inheritdoc />
    protected override async Task ExecuteOnVmAsync(CliContext context, VirtualMachine vm, IReadOnlyList<string> parameters)
    {
        bool wait = parameters.Count > 0 && Keyword(parameters, 0, "-wait") == "-wait";
        RequireState(vm, VmState.Running);

        var clock = Stopwatch.StartNew();
        while (true)
        {
            IReadOnlyList<string> addresses = GuestAddressFormat.Select(
                await context.Services.GuestInfo.GetAddressesAsync(vm.Id, context.CancellationToken));
            string? address = addresses.FirstOrDefault(a => !a.StartsWith(SelfAssignedPrefix, StringComparison.Ordinal))
                ?? (wait ? null : addresses.FirstOrDefault());
            if (address is not null)
            {
                context.Out.WriteLine(address);
                return;
            }

            if (!wait || clock.Elapsed >= context.RequiredWait)
            {
                throw new CliException(
                    $"The guest of \"{vm.Name}\" does not report an IP address. The guest must run the Hyper-V data exchange service and have a network connection.");
            }

            await Task.Delay(context.PollInterval, context.CancellationToken);
        }
    }
}
