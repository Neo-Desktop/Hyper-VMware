using System.Reflection;
using HyperVmware.Services.Updates;

namespace HyperVmware.Preferences.Tests;

/// <summary>
/// Tests for <see cref="AppVersion"/>.
/// </summary>
public sealed class AppVersionTests
{
    /// <summary>
    /// Reads a version that must be good.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The version.</returns>
    internal static AppVersion V(string text)
    {
        Assert.True(AppVersion.TryParse(text, out AppVersion? version), text);
        return version;
    }

    /// <summary>The parts of a nightly version with a commit.</summary>
    [Fact]
    public void ParsesNightlyVersion()
    {
        AppVersion version = V("0.1.0-nightly.20261217+0f3c2e1abc");

        Assert.Equal((0, 1, 0), (version.Major, version.Minor, version.Patch));
        Assert.Equal("nightly.20261217", version.Prerelease);
        Assert.Equal("0f3c2e1abc", version.Build);
        Assert.Equal(new DateOnly(2026, 12, 17), version.NightlyDate);
        Assert.True(version.IsNightly);
        Assert.Equal("0.1.0-nightly.20261217", version.ToString());
    }

    /// <summary>A tag with "v" in front is read.</summary>
    [Fact]
    public void ParsesTag()
    {
        AppVersion version = V("v1.2.3-rc.1");
        Assert.Equal("1.2.3-rc.1", version.ToString());
        Assert.False(version.IsNightly);
    }

    /// <summary>Text that is not a version is refused.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nightly")]
    [InlineData("v1")]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("1.2.x")]
    [InlineData("1.2.3-")]
    [InlineData("1.2.3-rc..1")]
    [InlineData("1.2.3+")]
    [InlineData("-1.2.3")]
    public void RefusesBadText(string? text) => Assert.False(AppVersion.TryParse(text, out _));

    /// <summary>The order follows Semantic Versioning 2.0.</summary>
    [Theory]
    [InlineData("1.0.0-alpha", "1.0.0-alpha.1")]
    [InlineData("1.0.0-alpha.1", "1.0.0-alpha.beta")]
    [InlineData("1.0.0-alpha.beta", "1.0.0-beta")]
    [InlineData("1.0.0-beta.2", "1.0.0-beta.11")]
    [InlineData("1.0.0-rc.1", "1.0.0")]
    [InlineData("0.1.0-nightly.20261217", "0.1.0")]
    [InlineData("0.1.0-nightly.20261217", "0.1.0-nightly.20261218")]
    [InlineData("0.9.9", "0.10.0")]
    [InlineData("1.9.0", "2.0.0")]
    public void OrderFollowsSemVer(string older, string newer)
    {
        Assert.True(V(older).CompareTo(V(newer)) < 0);
        Assert.True(V(newer).CompareTo(V(older)) > 0);
    }

    /// <summary>The build part does not change the order or equality.</summary>
    [Fact]
    public void BuildIsIgnored()
    {
        Assert.Equal(V("1.0.0+aaa"), V("1.0.0+bbb"));
        Assert.Equal(V("1.0.0+aaa").GetHashCode(), V("1.0.0").GetHashCode());
    }

    /// <summary>A short commit matches the long commit. Unknown commits do not match.</summary>
    [Fact]
    public void CommitPrefixMatches()
    {
        AppVersion version = V("0.1.0-nightly.20261217+0f3c2e1abcdef0123");
        Assert.True(version.IsCommit("0F3C2E1"));
        Assert.False(version.IsCommit("1234567"));
        Assert.False(version.IsCommit(null));
        Assert.False(version.IsCommit("main"));
        Assert.False(V("1.0.0").IsCommit("0f3c2e1"));
    }

    /// <summary>The version of this test assembly can be read.</summary>
    [Fact]
    public void ReadsAssemblyVersion()
    {
        AppVersion version = AppVersion.FromAssembly(Assembly.GetExecutingAssembly());
        Assert.True(version.CompareTo(V("0.0.0")) >= 0);
    }
}

/// <summary>
/// Tests for <see cref="BuildInfo"/> and <see cref="ProjectLinks"/>.
/// </summary>
public sealed class BuildInfoTests
{
    /// <summary>The build data gives the build type, a short commit and a problem report body.</summary>
    [Fact]
    public void DescribesNightlyBuild()
    {
        var info = new BuildInfo(AppVersionTests.V("0.1.0-nightly.20261217+0123456789abcdef"), ".NET 8.0.11", "Windows", "X64");

        Assert.Equal("Nightly build", info.Channel);
        Assert.Equal("0123456789ab", info.Commit);
        Assert.Contains("- Version: 0.1.0-nightly.20261217\n", info.ToMarkdown());
        Assert.StartsWith("## What happened", info.ToIssueBody());
        Assert.Contains("- Runtime: .NET 8.0.11", info.ToIssueBody());
    }

    /// <summary>A release without a commit gives "Release" and "unknown".</summary>
    [Fact]
    public void DescribesRelease()
    {
        var info = new BuildInfo(AppVersionTests.V("1.2.0"), "r", "o", "a");
        Assert.Equal("Release", info.Channel);
        Assert.Equal("unknown", info.Commit);
        Assert.Equal("Prerelease", (info with { Version = AppVersionTests.V("1.2.0-rc.1") }).Channel);
    }

    /// <summary>The new issue address escapes the body, so that the text stays one query value.</summary>
    [Fact]
    public void NewIssueEscapesText()
    {
        string url = ProjectLinks.NewIssue("A & B", "line 1\nline 2");
        Assert.StartsWith(ProjectLinks.Home + "/issues/new?title=A%20%26%20B&body=line%201%0Aline%202", url);
        Assert.Equal(ProjectLinks.Home + "/blob/main/docs/USER-GUIDE.md", ProjectLinks.Doc("USER-GUIDE.md"));
    }

    /// <summary>The license links go to the license files in the root of the repository.</summary>
    [Fact]
    public void LicenseLinksPointToRootFiles()
    {
        Assert.Equal(ProjectLinks.Home + "/blob/main/LICENSE", ProjectLinks.License);
        Assert.Equal(ProjectLinks.Home + "/blob/main/LICENSING.md", ProjectLinks.Licensing);
    }
}
