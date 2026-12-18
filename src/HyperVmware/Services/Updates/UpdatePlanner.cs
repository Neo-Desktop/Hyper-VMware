using HyperVmware.Preferences;

namespace HyperVmware.Services.Updates;

/// <summary>
/// A newer build that the user can download.
/// </summary>
/// <param name="Release">The release.</param>
/// <param name="VersionText">The version to show, for example "1.2.0" or "nightly.20261217".</param>
/// <param name="DownloadUrl">The zip file for this computer, or the release page when the release has no such file.</param>
public sealed record UpdateOffer(ReleaseInfo Release, string VersionText, string DownloadUrl);

/// <summary>
/// Selects the newer build to offer from a release list. All the methods are pure, so that the unit tests can examine them.
/// </summary>
public static class UpdatePlanner
{
    /// <summary>The time between two automatic checks.</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromDays(1);

    /// <summary>
    /// Tells if an automatic check is due.
    /// </summary>
    /// <param name="lastCheck">The time of the last check, or null before the first check.</param>
    /// <param name="now">The time now.</param>
    /// <returns>True when there was no check, when the last check is one day old or older, or when the clock went back.</returns>
    public static bool IsCheckDue(DateTimeOffset? lastCheck, DateTimeOffset now) =>
        lastCheck is not { } last || now - last >= CheckInterval || last > now;

    /// <summary>
    /// Finds the build to offer.
    /// </summary>
    /// <param name="current">The running version.</param>
    /// <param name="releases">The releases from GitHub.</param>
    /// <param name="channel">The update channel.</param>
    /// <param name="architecture">The architecture of this computer, for example "x64" or "arm64".</param>
    /// <returns>The offer, or null when the running build is the newest build of the channel.</returns>
    /// <remarks>
    /// The stable channel offers the newest release without a pre-release part, when it is newer than the running version.
    /// A running nightly build compares a prerelease with the same numbers (for example 1.3.0-rc.1 and 1.3.0-nightly.20261219)
    /// by date, because the nightly part sorts before "rc" in Semantic Versioning but can be a later build.
    /// The nightly channel first offers the newest tagged release (release candidates included) when it is newer.
    /// Then it offers the nightly release when it is newer than the running build:
    /// <list type="bullet">
    /// <item>for a running nightly build, when its date is later, or when the date is the same and the commit is different;</item>
    /// <item>for a running tagged release, when the nightly release was published after that release;</item>
    /// <item>for a running build that has no release (a local build), always.</item>
    /// </list>
    /// </remarks>
    public static UpdateOffer? Find(AppVersion current, IEnumerable<ReleaseInfo> releases, UpdateChannel channel, string architecture)
    {
        bool includePrereleases = channel == UpdateChannel.Nightly;
        ReleaseInfo? newestTagged = null;
        AppVersion? newestVersion = null;
        ReleaseInfo? nightly = null;
        ReleaseInfo? currentRelease = null;
        foreach (ReleaseInfo release in releases)
        {
            if (release.IsDraft)
            {
                continue;
            }

            if (release.IsNightly)
            {
                nightly ??= release;
                continue;
            }

            if (release.Version is not { } version)
            {
                continue;
            }

            if (version.Equals(current))
            {
                currentRelease = release;
            }

            bool allowed = includePrereleases || (!release.IsPrerelease && !version.IsPrerelease);
            if (allowed && (newestVersion is null || version.CompareTo(newestVersion) > 0))
            {
                newestTagged = release;
                newestVersion = version;
            }
        }

        if (newestTagged is not null && newestVersion is not null && IsTaggedNewer(current, newestTagged, newestVersion))
        {
            return MakeOffer(newestTagged, newestVersion.ToString(), architecture);
        }

        if (channel == UpdateChannel.Nightly && nightly is not null && IsNightlyNewer(current, currentRelease, nightly))
        {
            string text = nightly.NightlyDate is { } date ? $"nightly.{date:yyyyMMdd}" : "nightly";
            return MakeOffer(nightly, text, architecture);
        }

        return null;
    }

    /// <summary>
    /// Tells if a tagged release is newer than the running build.
    /// </summary>
    /// <param name="current">The running version.</param>
    /// <param name="release">The tagged release.</param>
    /// <param name="version">The version of the release.</param>
    /// <returns>
    /// True when the version is newer by Semantic Versioning. For a running nightly build and a prerelease with the same
    /// numbers, true only when the prerelease was published after the date of the nightly build.
    /// </returns>
    private static bool IsTaggedNewer(AppVersion current, ReleaseInfo release, AppVersion version)
    {
        bool sameNumbers = version.Major == current.Major && version.Minor == current.Minor && version.Patch == current.Patch;
        if (current.NightlyDate is { } runningDate && sameNumbers && version.IsPrerelease)
        {
            return release.PublishedAt is { } published && DateOnly.FromDateTime(published.UtcDateTime) > runningDate;
        }

        return version.CompareTo(current) > 0;
    }

    /// <summary>
    /// Tells if the nightly release is newer than the running build.
    /// </summary>
    /// <param name="current">The running version.</param>
    /// <param name="currentRelease">The tagged release of the running version, or null.</param>
    /// <param name="nightly">The nightly release.</param>
    /// <returns>True when the nightly release is newer.</returns>
    private static bool IsNightlyNewer(AppVersion current, ReleaseInfo? currentRelease, ReleaseInfo nightly)
    {
        if (current.NightlyDate is { } runningDate)
        {
            if (nightly.NightlyDate is not { } nightlyDate)
            {
                return false;
            }

            int compare = nightlyDate.CompareTo(runningDate);
            return compare > 0
                || (compare == 0 && current.Build.Length >= 7 && nightly.TargetCommit is { Length: >= 7 } commit && !current.IsCommit(commit));
        }

        if (currentRelease is null)
        {
            return true;
        }

        return nightly.PublishedAt is { } nightlyAt && currentRelease.PublishedAt is { } releaseAt && nightlyAt > releaseAt;
    }

    /// <summary>
    /// Makes an offer with the zip file for this computer, or with the release page.
    /// </summary>
    /// <param name="release">The release.</param>
    /// <param name="versionText">The version to show.</param>
    /// <param name="architecture">The architecture of this computer.</param>
    /// <returns>The offer.</returns>
    private static UpdateOffer MakeOffer(ReleaseInfo release, string versionText, string architecture) =>
        new(release, versionText, release.FindPackage(architecture)?.DownloadUrl ?? release.HtmlUrl);
}
