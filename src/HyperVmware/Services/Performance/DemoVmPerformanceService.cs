using HyperVmware.Performance;

namespace HyperVmware.Services.Performance;

/// <summary>
/// Gives sample performance values for demo mode. The values change smoothly with time,
/// and each virtual machine has a different pattern, so that the graphs look like a real guest.
/// </summary>
public sealed class DemoVmPerformanceService : VmPerformanceServiceBase
{
    private readonly Func<DateTime> _clock;

    /// <summary>
    /// Makes the service with the system clock.
    /// </summary>
    public DemoVmPerformanceService()
        : this(() => DateTime.UtcNow)
    {
    }

    /// <summary>
    /// Makes the service with a specified clock. The screenshot tool uses it to fill the graphs at once.
    /// </summary>
    /// <param name="clock">Gives the time of each sample.</param>
    public DemoVmPerformanceService(Func<DateTime> clock)
    {
        _clock = clock;
    }

    /// <summary>
    /// Makes one sample for a virtual machine at a time. The result is the same for the same arguments.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="time">The time of the sample.</param>
    /// <param name="includeGuestData">True to add the guest data.</param>
    /// <returns>The sample.</returns>
    public static VmPerformanceSample Sample(string vmId, DateTime time, bool includeGuestData)
    {
        int seed = StableHash(vmId);
        double t = time.Ticks / (double)TimeSpan.TicksPerSecond;
        double phase = (seed & 0xFF) / 40.0;

        // Two waves and a small noise term give a load that looks real.
        double cpu = 22 + (14 * Math.Sin((t / 9) + phase)) + (8 * Math.Sin((t / 2.3) + (2 * phase))) + Noise(seed, t, 6);
        double memoryMB = 2048 + (256 * Math.Sin((t / 60) + phase)) + ((seed >> 8) & 0x3FF);
        double read = Math.Max(0, (900 * 1024 * Math.Sin((t / 5) + phase)) + Noise(seed + 1, t, 300 * 1024));
        double write = Math.Max(0, (400 * 1024 * Math.Sin((t / 7) + (3 * phase))) + Noise(seed + 2, t, 200 * 1024));
        double received = Math.Max(0, (120 * 1024) + (100 * 1024 * Math.Sin((t / 4) + phase)) + Noise(seed + 3, t, 40 * 1024));
        double sent = Math.Max(0, (30 * 1024) + (25 * 1024 * Math.Sin((t / 6) + phase)) + Noise(seed + 4, t, 10 * 1024));

        return new VmPerformanceSample
        {
            CpuPercent = Math.Clamp(cpu, 0, 100),
            MemoryAssignedMB = memoryMB,
            DiskReadBytesPerSecond = read,
            DiskWriteBytesPerSecond = write,
            NetworkReceivedBytesPerSecond = received,
            NetworkSentBytesPerSecond = sent,
            GuestAddresses = includeGuestData
                ? [$"192.168.50.{10 + ((seed >> 4) & 0x7F)}", $"fe80::215:5dff:fe00:{seed & 0xFFFF:x}", $"fd00:50::{10 + ((seed >> 4) & 0x7F):x}"]
                : null,
            GuestOperatingSystem = includeGuestData ? "Demo guest operating system" : null,
        };
    }

    /// <inheritdoc />
    protected override Task<VmPerformanceSample> GetSampleCoreAsync(string vmId, string vmName, bool includeGuestData, CancellationToken cancellationToken)
        => Task.FromResult(Sample(vmId, _clock(), includeGuestData));

    /// <inheritdoc />
    protected override Task<IReadOnlyDictionary<string, VmPerformanceSample>> GetOverviewSamplesCoreAsync(string[] vmIds, CancellationToken cancellationToken)
    {
        DateTime now = _clock();
        IReadOnlyDictionary<string, VmPerformanceSample> result = vmIds.ToDictionary(
            id => id,
            id => Sample(id, now, includeGuestData: false) with
            {
                DiskReadBytesPerSecond = null,
                DiskWriteBytesPerSecond = null,
                NetworkReceivedBytesPerSecond = null,
                NetworkSentBytesPerSecond = null,
            },
            StringComparer.Ordinal);
        return Task.FromResult(result);
    }

    /// <summary>
    /// Gives a noise value that is the same for the same seed and second.
    /// </summary>
    /// <param name="seed">The seed.</param>
    /// <param name="t">The time in seconds.</param>
    /// <param name="amplitude">The largest absolute value.</param>
    /// <returns>A value from -amplitude to amplitude.</returns>
    private static double Noise(int seed, double t, double amplitude)
    {
        uint x = unchecked((uint)seed * 2654435761u) ^ (uint)(long)Math.Floor(t);
        x ^= x >> 13;
        x = unchecked(x * 1274126177u);
        x ^= x >> 16;
        return ((x / (double)uint.MaxValue) * 2 - 1) * amplitude;
    }

    /// <summary>
    /// Gives a hash of a text that does not change between runs, as string.GetHashCode can.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The hash.</returns>
    private static int StableHash(string text)
    {
        unchecked
        {
            int hash = (int)2166136261;
            foreach (char c in text.ToUpperInvariant())
            {
                hash = (hash ^ c) * 16777619;
            }

            return hash & 0x7FFFFFFF;
        }
    }
}
