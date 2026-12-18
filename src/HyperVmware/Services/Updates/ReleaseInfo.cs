using System.Text.RegularExpressions;

namespace HyperVmware.Services.Updates;

/// <summary>
/// One file of a release.
/// </summary>
/// <param name="Name">The file name, for example "HyperVmware-v1.2.0-win-x64.zip".</param>
/// <param name="DownloadUrl">The download address.</param>
public sealed record ReleaseAsset(string Name, string DownloadUrl);

/// <summary>
/// One GitHub release, with only the data that the update check uses.
/// </summary>
/// <param name="Tag">The tag, for example "v1.2.0" or "nightly".</param>
/// <param name="Name">The title of the release, for example "Nightly build (nightly.20261217)".</param>
/// <param name="IsPrerelease">True for a prerelease.</param>
/// <param name="IsDraft">True for a draft. The update check ignores drafts.</param>
/// <param name="PublishedAt">The time of publication, or null for a draft.</param>
/// <param name="HtmlUrl">The address of the release page.</param>
/// <param name="TargetCommit">The commit or branch of the release, or null when it is not known.</param>
/// <param name="Assets">The files of the release.</param>
public sealed partial record ReleaseInfo(
    string Tag,
    string Name,
    bool IsPrerelease,
    bool IsDraft,
    DateTimeOffset? PublishedAt,
    string HtmlUrl,
    string? TargetCommit,
    IReadOnlyList<ReleaseAsset> Assets)
{
    /// <summary>The tag of the rolling nightly prerelease.</summary>
    public const string NightlyTag = "nightly";

    /// <summary>True when the release is the rolling nightly prerelease.</summary>
    public bool IsNightly => string.Equals(Tag, NightlyTag, StringComparison.OrdinalIgnoreCase);

    /// <summary>The version of a release with a version tag. Null for the nightly release and for other tags.</summary>
    public AppVersion? Version => !IsNightly && Tag.StartsWith('v') && AppVersion.TryParse(Tag, out AppVersion? v) ? v : null;

    /// <summary>
    /// The build date of the nightly release, from its title ("nightly.20261217") or its file names ("nightly-20261217").
    /// Null when the release is not the nightly release or the date cannot be read.
    /// </summary>
    public DateOnly? NightlyDate
    {
        get
        {
            if (!IsNightly)
            {
                return null;
            }

            Match match = NightlyDatePattern().Match(Name);
            for (int i = 0; !match.Success && i < Assets.Count; i++)
            {
                match = NightlyDatePattern().Match(Assets[i].Name);
            }

            return match.Success ? AppVersion.ParseDate(match.Groups[1].ValueSpan) : null;
        }
    }

    /// <summary>
    /// Finds the zip file of the application for a processor architecture.
    /// </summary>
    /// <param name="architecture">The runtime identifier suffix, for example "x64" or "arm64".</param>
    /// <returns>The file, or null when the release has no file for the architecture.</returns>
    public ReleaseAsset? FindPackage(string architecture)
    {
        string suffix = $"-win-{architecture}.zip";
        return Assets.FirstOrDefault(a =>
            a.Name.StartsWith("HyperVmware-", StringComparison.OrdinalIgnoreCase)
            && a.Name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The pattern of a nightly date: "nightly" followed by "." or "-" and eight digits.</summary>
    [GeneratedRegex(@"nightly[.\-](\d{8})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NightlyDatePattern();
}
