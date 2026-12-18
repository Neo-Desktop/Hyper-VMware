using System.Text;
using HyperVmware.Services.Updates;
using static HyperVmware.Preferences.Tests.AppVersionTests;

namespace HyperVmware.Preferences.Tests;

/// <summary>
/// Tests for <see cref="UpdatePlanner"/>, <see cref="ReleaseInfo"/> and <see cref="GitHubReleaseClient.ParseAsync"/>.
/// </summary>
public sealed class UpdatePlannerTests
{
    private static readonly DateTimeOffset Day1 = new(2026, 12, 1, 6, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Makes a release with zip files for both architectures.
    /// </summary>
    /// <param name="tag">The tag.</param>
    /// <param name="published">The time of publication.</param>
    /// <param name="prerelease">True for a prerelease.</param>
    /// <param name="draft">True for a draft.</param>
    /// <param name="commit">The target commit.</param>
    /// <param name="name">The title. Null uses the tag.</param>
    /// <returns>The release.</returns>
    private static ReleaseInfo Release(
        string tag, DateTimeOffset published, bool prerelease = false, bool draft = false, string? commit = null, string? name = null)
    {
        string label = tag == ReleaseInfo.NightlyTag ? $"nightly-{published:yyyyMMdd}" : tag;
        return new ReleaseInfo(
            tag,
            name ?? tag,
            prerelease || tag == ReleaseInfo.NightlyTag,
            draft,
            published,
            $"https://example.test/{tag}",
            commit,
            new[]
            {
                new ReleaseAsset($"HyperVmware-{label}-win-x64.zip", $"https://example.test/{tag}/x64.zip"),
                new ReleaseAsset($"HyperVmware-{label}-win-arm64.zip", $"https://example.test/{tag}/arm64.zip"),
                new ReleaseAsset($"HyperVmware-GuestAdditions-{label}.iso", $"https://example.test/{tag}/ga.iso"),
            });
    }

    private static readonly ReleaseInfo[] Releases =
    {
        Release("nightly", Day1.AddDays(20), commit: "abcdef0123456789"),
        Release("v1.3.0-rc.1", Day1.AddDays(15), prerelease: true),
        Release("v1.2.0", Day1.AddDays(10)),
        Release("v2.0.0", Day1.AddDays(12), draft: true),
        Release("v1.1.0", Day1),
        Release("some-tag", Day1),
    };

    /// <summary>The stable channel offers the newest release without a pre-release part, and the zip file of the architecture.</summary>
    [Fact]
    public void StableOffersNewestRelease()
    {
        UpdateOffer? offer = UpdatePlanner.Find(V("1.1.0"), Releases, UpdateChannel.Stable, "arm64");

        Assert.NotNull(offer);
        Assert.Equal("1.2.0", offer.VersionText);
        Assert.Equal("https://example.test/v1.2.0/arm64.zip", offer.DownloadUrl);
    }

    /// <summary>The stable channel ignores drafts, prereleases and the nightly release.</summary>
    [Theory]
    [InlineData("1.2.0")]
    [InlineData("1.3.0-rc.1")]
    [InlineData("5.0.0")]
    public void StableOffersNothingWhenCurrent(string current) =>
        Assert.Null(UpdatePlanner.Find(V(current), Releases, UpdateChannel.Stable, "x64"));

    /// <summary>A nightly build on the stable channel gets the release with the same numbers.</summary>
    [Fact]
    public void NightlyBuildGetsItsRelease()
    {
        UpdateOffer? offer = UpdatePlanner.Find(V("1.2.0-nightly.20261205"), Releases, UpdateChannel.Stable, "x64");
        Assert.Equal("1.2.0", offer?.VersionText);
    }

    /// <summary>The nightly channel offers a newer release candidate first.</summary>
    [Fact]
    public void NightlyChannelPrefersNewerTag()
    {
        UpdateOffer? offer = UpdatePlanner.Find(V("1.2.0"), Releases, UpdateChannel.Nightly, "x64");
        Assert.Equal("1.3.0-rc.1", offer?.VersionText);
    }

    /// <summary>A nightly build older than a release candidate with the same numbers gets the release candidate.</summary>
    [Fact]
    public void OlderNightlyGetsReleaseCandidate()
    {
        UpdateOffer? offer = UpdatePlanner.Find(V("1.3.0-nightly.20261210"), Releases, UpdateChannel.Nightly, "x64");
        Assert.Equal("1.3.0-rc.1", offer?.VersionText);
    }

    /// <summary>The nightly channel offers the nightly release to an older nightly build.</summary>
    [Fact]
    public void NightlyChannelOffersNewerNightly()
    {
        UpdateOffer? offer = UpdatePlanner.Find(V("1.3.0-nightly.20261219+0000000aaa"), Releases, UpdateChannel.Nightly, "x64");

        Assert.NotNull(offer);
        Assert.Equal("nightly.20261221", offer.VersionText);
        Assert.Equal("https://example.test/nightly/x64.zip", offer.DownloadUrl);
    }

    /// <summary>The same nightly date with the same commit gives no offer. A different commit gives an offer.</summary>
    [Fact]
    public void SameDayNightlyComparesCommit()
    {
        Assert.Null(UpdatePlanner.Find(V("1.3.0-nightly.20261221+abcdef0"), Releases, UpdateChannel.Nightly, "x64"));
        Assert.NotNull(UpdatePlanner.Find(V("1.3.0-nightly.20261221+1234567"), Releases, UpdateChannel.Nightly, "x64"));
        Assert.Null(UpdatePlanner.Find(V("1.3.0-nightly.20261221"), Releases, UpdateChannel.Nightly, "x64"));
        Assert.Null(UpdatePlanner.Find(V("1.3.0-nightly.20261230"), Releases, UpdateChannel.Nightly, "x64"));
    }

    /// <summary>A tagged release gets the nightly release only when it was published later.</summary>
    [Fact]
    public void TaggedReleaseComparesPublicationTime()
    {
        Assert.NotNull(UpdatePlanner.Find(V("1.3.0-rc.1"), Releases, UpdateChannel.Nightly, "x64"));

        ReleaseInfo[] oldNightly = { Release("nightly", Day1.AddDays(1)), Release("v1.2.0", Day1.AddDays(10)) };
        Assert.Null(UpdatePlanner.Find(V("1.2.0"), oldNightly, UpdateChannel.Nightly, "x64"));
    }

    /// <summary>A local build without a release gets the nightly release on the nightly channel.</summary>
    [Fact]
    public void LocalBuildGetsNightly()
    {
        UpdateOffer? offer = UpdatePlanner.Find(V("9.0.0"), Releases, UpdateChannel.Nightly, "x64");
        Assert.Equal("nightly.20261221", offer?.VersionText);
    }

    /// <summary>A release without a zip file for the architecture offers its release page.</summary>
    [Fact]
    public void MissingPackageGivesReleasePage()
    {
        var release = new ReleaseInfo("v3.0.0", "v3.0.0", false, false, Day1, "https://example.test/page", null, Array.Empty<ReleaseAsset>());
        UpdateOffer? offer = UpdatePlanner.Find(V("1.0.0"), new[] { release }, UpdateChannel.Stable, "x64");
        Assert.Equal("https://example.test/page", offer?.DownloadUrl);
    }

    /// <summary>The nightly date comes from the title, or else from the file names.</summary>
    [Theory]
    [InlineData("Nightly build (nightly.20261217)", "HyperVmware-nightly-20260101-win-x64.zip", 2026, 12, 17)]
    [InlineData("Nightly build", "HyperVmware-nightly-20260101-win-x64.zip", 2026, 1, 1)]
    public void NightlyDateFromTitleOrFiles(string title, string asset, int year, int month, int day)
    {
        var release = new ReleaseInfo("nightly", title, true, false, Day1, "u", null, new[] { new ReleaseAsset(asset, "d") });
        Assert.Equal(new DateOnly(year, month, day), release.NightlyDate);
    }

    /// <summary>An automatic check is due after one day, before the first check and after a clock change.</summary>
    [Fact]
    public void CheckSchedule()
    {
        Assert.True(UpdatePlanner.IsCheckDue(null, Day1));
        Assert.False(UpdatePlanner.IsCheckDue(Day1, Day1.AddHours(23)));
        Assert.True(UpdatePlanner.IsCheckDue(Day1, Day1.AddDays(1)));
        Assert.True(UpdatePlanner.IsCheckDue(Day1.AddDays(3), Day1));
    }

    /// <summary>The parser reads the GitHub fields and ignores items without a tag.</summary>
    [Fact]
    public async Task ParsesGitHubJson()
    {
        const string Json = """
            [
              { "tag_name": "nightly", "name": "Nightly build (nightly.20261217)", "prerelease": true, "draft": false,
                "published_at": "2026-12-17T06:30:00Z", "html_url": "https://github.com/o/r/releases/tag/nightly",
                "target_commitish": "0f3c2e1abc",
                "assets": [ { "name": "HyperVmware-nightly-20261217-win-x64.zip", "browser_download_url": "https://dl/x64.zip" },
                            { "name": "broken" } ] },
              { "name": "no tag" },
              { "tag_name": "v1.0.0", "draft": true, "published_at": null }
            ]
            """;

        IReadOnlyList<ReleaseInfo> releases = await GitHubReleaseClient.ParseAsync(new MemoryStream(Encoding.UTF8.GetBytes(Json)));

        Assert.Equal(2, releases.Count);
        ReleaseInfo nightly = releases[0];
        Assert.True(nightly.IsNightly);
        Assert.True(nightly.IsPrerelease);
        Assert.Equal(new DateOnly(2026, 12, 17), nightly.NightlyDate);
        Assert.Equal("0f3c2e1abc", nightly.TargetCommit);
        Assert.Equal(new DateTimeOffset(2026, 12, 17, 6, 30, 0, TimeSpan.Zero), nightly.PublishedAt);
        Assert.Equal("https://dl/x64.zip", Assert.Single(nightly.Assets).DownloadUrl);

        ReleaseInfo draft = releases[1];
        Assert.True(draft.IsDraft);
        Assert.Null(draft.PublishedAt);
        Assert.Equal("v1.0.0", draft.Name);
        Assert.Equal(V("1.0.0"), draft.Version);
    }

    /// <summary>A JSON object instead of an array is an error.</summary>
    [Fact]
    public async Task RefusesNonArray() =>
        await Assert.ThrowsAnyAsync<System.Text.Json.JsonException>(() =>
            GitHubReleaseClient.ParseAsync(new MemoryStream(Encoding.UTF8.GetBytes("{\"message\":\"Not Found\"}"))));
}
