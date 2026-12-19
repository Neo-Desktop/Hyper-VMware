using HyperVmware.Networking.FibreChannel;

namespace HyperVmware.Services;

/// <summary>
/// Gives sample Fibre Channel ports and virtual SANs, and keeps changes in memory. Start the application with --demo to use it.
/// The demo virtual machine settings read the same SANs, so that a new SAN shows in the Fibre Channel adapter page.
/// </summary>
public sealed class DemoVirtualSanService : VirtualSanServiceBase
{
    private static readonly object Gate = new();

    /// <summary>The ports of two sample host bus adapters with two ports each.</summary>
    public static IReadOnlyList<HostFcPort> Ports { get; } = new HostFcPort[]
    {
        new(@"demo:fcswitch:1", "Emulex LPe32002-M2 Port 1", "20000090FA9C1A10", "10000090FA9C1A10", true),
        new(@"demo:fcswitch:2", "Emulex LPe32002-M2 Port 2", "20000090FA9C1A11", "10000090FA9C1A11", true),
        new(@"demo:fcswitch:3", "QLogic QLE2742 Port 1", "2000F4E9D4A1B2C0", "2100F4E9D4A1B2C0", true),
        new(@"demo:fcswitch:4", "QLogic QLE2742 Port 2", "2000F4E9D4A1B2C1", "2100F4E9D4A1B2C1", false),
    };

    // The SANs and the range are static, so that changes stay while the application runs.
    private static List<VirtualSan> s_sans = new()
    {
        new VirtualSan("Production SAN", "Fabric A and fabric B of the storage array.", new[] { Ports[0].Id, Ports[2].Id }),
    };

    private static FcAddressRange s_range = new("C003FF0000FFFF00", "C003FF2F00A70000", "C003FF2F00A7FFFF");

    /// <summary>The names of the demo SANs now.</summary>
    public static IReadOnlyList<string> SanNames
    {
        get
        {
            lock (Gate)
            {
                return s_sans.Select(s => s.Name).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
        }
    }

    /// <summary>The demo address range now.</summary>
    public static FcAddressRange Range
    {
        get
        {
            lock (Gate)
            {
                return s_range;
            }
        }
    }

    /// <inheritdoc />
    public override string HostDisplayName => "DEMO-HOST";

    /// <inheritdoc />
    public override Task ConnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public override Task<IReadOnlyList<HostFcPort>> GetPortsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<HostFcPort>>(Ports);

    /// <inheritdoc />
    public override Task<IReadOnlyList<VirtualSan>> GetSansAsync(CancellationToken cancellationToken = default)
    {
        lock (Gate)
        {
            return Task.FromResult<IReadOnlyList<VirtualSan>>(s_sans.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList());
        }
    }

    /// <inheritdoc />
    public override Task<FcAddressRange> GetAddressRangeAsync(CancellationToken cancellationToken = default) => Task.FromResult(Range);

    /// <inheritdoc />
    protected override Task CreateCoreAsync(VirtualSan san, CancellationToken cancellationToken) =>
        Change(list => list.Add(san));

    /// <inheritdoc />
    protected override Task ModifyCoreAsync(VirtualSan san, CancellationToken cancellationToken) =>
        Change(list => list[list.FindIndex(s => string.Equals(s.Name, san.Name, StringComparison.OrdinalIgnoreCase))] = san);

    /// <inheritdoc />
    protected override Task RemoveCoreAsync(VirtualSan san, CancellationToken cancellationToken) =>
        Change(list => list.RemoveAll(s => string.Equals(s.Name, san.Name, StringComparison.OrdinalIgnoreCase)));

    /// <inheritdoc />
    protected override Task SetAddressRangeCoreAsync(FcAddressRange range, CancellationToken cancellationToken)
    {
        lock (Gate)
        {
            s_range = range;
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Changes the SAN list under the lock.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <returns>A completed task.</returns>
    private static Task Change(Action<List<VirtualSan>> change)
    {
        lock (Gate)
        {
            var copy = s_sans.ToList();
            change(copy);
            s_sans = copy;
        }

        return Task.CompletedTask;
    }
}
