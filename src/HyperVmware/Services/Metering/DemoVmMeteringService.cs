using HyperVmware.Metering;

namespace HyperVmware.Services.Metering;

/// <summary>
/// Gives sample resource metering values. The application uses it with --demo, and the unit tests use it with a clock that they set.
/// Each virtual machine has fixed sample rates from its GUID, so the totals grow with the time since metering started.
/// </summary>
public sealed class DemoVmMeteringService : VmMeteringServiceBase
{
    private readonly object _lock = new();
    private readonly Dictionary<string, DateTime> _since = new(StringComparer.Ordinal);
    private readonly Func<DateTime> _clock;
    private readonly TimeSpan _delay;

    /// <summary>
    /// Makes the demo service.
    /// </summary>
    /// <param name="clock">Gives the time now. Null for <see cref="DateTime.UtcNow"/>.</param>
    /// <param name="delay">The time that each operation waits, to look like a real host. Null for 200 ms. Use zero in tests.</param>
    /// <param name="enabledVmIds">The virtual machines that have metering on at the start, since one day and three hours.</param>
    public DemoVmMeteringService(Func<DateTime>? clock = null, TimeSpan? delay = null, IEnumerable<string>? enabledVmIds = null)
    {
        _clock = clock ?? (() => DateTime.UtcNow);
        _delay = delay ?? TimeSpan.FromMilliseconds(200);
        foreach (string id in enabledVmIds ?? Array.Empty<string>())
        {
            _since[id.ToUpperInvariant()] = _clock() - TimeSpan.FromHours(27);
        }
    }

    /// <inheritdoc />
    protected override async Task<IReadOnlyDictionary<string, VmMeteringReport>> GetReportsCoreAsync(string[] vmIds, CancellationToken cancellationToken)
    {
        await Task.Delay(_delay, cancellationToken);
        DateTime now = _clock();
        lock (_lock)
        {
            return vmIds.ToDictionary(
                id => id,
                id => _since.TryGetValue(id, out DateTime since) ? Sample(id, now - since) : VmMeteringReport.Disabled(id),
                StringComparer.Ordinal);
        }
    }

    /// <inheritdoc />
    protected override async Task ControlCoreAsync(string vmId, ushort operation, CancellationToken cancellationToken)
    {
        await Task.Delay(_delay, cancellationToken);
        lock (_lock)
        {
            switch (operation)
            {
                case Enable:
                    _since.TryAdd(vmId, _clock());
                    break;
                case Disable:
                    _since.Remove(vmId);
                    break;
                default:
                    if (!_since.ContainsKey(vmId))
                    {
                        throw new HyperVServiceException("Resource metering is off for this virtual machine. Turn it on first.");
                    }

                    _since[vmId] = _clock();
                    break;
            }
        }
    }

    /// <summary>
    /// Makes the sample report of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="elapsed">The time since metering started.</param>
    /// <returns>The report.</returns>
    private static VmMeteringReport Sample(string vmId, TimeSpan elapsed)
    {
        // A fixed number from the GUID gives each virtual machine its own sample values.
        int seed = Guid.Parse(vmId).GetHashCode() & 0x7FFF;
        double hours = Math.Max(0, elapsed.TotalHours);
        double memory = 1024 + (seed % 7 * 512);
        return new VmMeteringReport
        {
            VmId = vmId,
            Enabled = true,
            Duration = elapsed,
            AverageCpuMhz = 200 + (seed % 900),
            AverageMemoryMegabytes = memory,
            MinimumMemoryMegabytes = memory * 0.75,
            MaximumMemoryMegabytes = memory * 1.25,
            TotalDiskMegabytes = 40960 + (seed % 20 * 1024),
            DiskReadMegabytes = hours * (150 + (seed % 100)),
            DiskWrittenMegabytes = hours * (60 + (seed % 50)),
            AverageNormalizedIops = 20 + (seed % 180),
            Network = new[]
            {
                new MeteredTraffic("0.0.0.0/0", hours * (30 + (seed % 40)), hours * (8 + (seed % 12))),
                new MeteredTraffic("::/0", hours * 2, hours * 0.5),
            },
        };
    }
}
