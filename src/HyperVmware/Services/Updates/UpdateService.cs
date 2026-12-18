using System.Runtime.InteropServices;
using HyperVmware.Preferences;

namespace HyperVmware.Services.Updates;

/// <summary>
/// The result of one update check.
/// </summary>
/// <param name="CheckedAt">The time of the check.</param>
/// <param name="Offer">The newer build, or null when there is none or the check failed.</param>
/// <param name="Error">The reason of a failure, or null when the check worked.</param>
public sealed record UpdateCheckResult(DateTimeOffset CheckedAt, UpdateOffer? Offer, string? Error)
{
    /// <summary>
    /// Gives a text for the user, for example "Version 1.2.0 is available." or "You have the newest version.".
    /// </summary>
    public string Summary => Error ?? (Offer is { } offer
        ? $"Version {offer.VersionText} is available."
        : "You have the newest version.");
}

/// <summary>
/// Looks for a newer build: it reads the releases and gives them to <see cref="UpdatePlanner"/>.
/// The service does not download or install anything. The user downloads the zip file in the web browser.
/// </summary>
public sealed class UpdateService
{
    private readonly IReleaseSource _source;
    private readonly Func<DateTimeOffset> _clock;

    /// <summary>
    /// Makes the service.
    /// </summary>
    /// <param name="source">The source of the releases.</param>
    /// <param name="current">The running version.</param>
    /// <param name="clock">Gives the time now. Null for the system clock.</param>
    /// <param name="architecture">The architecture of this computer. Null to read it from the operating system.</param>
    public UpdateService(IReleaseSource source, AppVersion current, Func<DateTimeOffset>? clock = null, string? architecture = null)
    {
        _source = source;
        Current = current;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        Architecture = architecture ?? (RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "arm64" : "x64");
    }

    /// <summary>The running version.</summary>
    public AppVersion Current { get; }

    /// <summary>The architecture of the zip file to offer: "x64" or "arm64".</summary>
    public string Architecture { get; }

    /// <summary>
    /// Looks for a newer build. The method does not throw for network or data errors: the result contains the error.
    /// </summary>
    /// <param name="channel">The update channel.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>The result.</returns>
    /// <exception cref="OperationCanceledException">The caller stopped the check.</exception>
    public async Task<UpdateCheckResult> CheckAsync(UpdateChannel channel, CancellationToken cancellationToken = default)
    {
        try
        {
            IReadOnlyList<ReleaseInfo> releases = await _source.GetReleasesAsync(cancellationToken).ConfigureAwait(false);
            return new UpdateCheckResult(_clock(), UpdatePlanner.Find(Current, releases, channel, Architecture), null);
        }
        catch (UpdateCheckException ex)
        {
            return new UpdateCheckResult(_clock(), null, ex.Message);
        }
    }
}
