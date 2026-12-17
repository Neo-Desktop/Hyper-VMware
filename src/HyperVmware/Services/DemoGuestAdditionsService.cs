using System.Collections.Concurrent;

namespace HyperVmware.Services;

/// <summary>
/// The Guest Additions service for the demo mode (--demo). It makes the real image on this
/// computer, but it only keeps a list of the virtual machines that "have" the disc.
/// </summary>
public sealed class DemoGuestAdditionsService : GuestAdditionsServiceBase
{
    /// <summary>The time that a simulated operation takes, so that the busy state is visible.</summary>
    private static readonly TimeSpan SimulatedDelay = TimeSpan.FromMilliseconds(400);

    private readonly ConcurrentDictionary<string, string> _media = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    protected override string StageImage() => BuildImage(LocalCacheDirectory);

    /// <inheritdoc />
    protected override bool InsertDisc(string vmId, string hostIsoPath)
    {
        Thread.Sleep(SimulatedDelay);
        _media[vmId] = hostIsoPath;
        return false;
    }

    /// <inheritdoc />
    protected override string? ReadInsertedMedia(string vmId) =>
        _media.TryGetValue(vmId, out string? path) ? path : null;
}
