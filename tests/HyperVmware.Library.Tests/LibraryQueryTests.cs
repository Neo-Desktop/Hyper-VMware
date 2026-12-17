using HyperVmware.Library;
using Xunit;

namespace HyperVmware.Library.Tests;

/// <summary>
/// Tests of the search syntax.
/// </summary>
public sealed class LibraryQueryTests
{
    private static readonly TestVm Web = new("1", "Web Server 01", "IIS front end", LibraryStateKind.On);
    private static readonly string[] WebTags = { "prod", "web" };

    /// <summary>
    /// Each syntax form finds or does not find the sample virtual machine.
    /// </summary>
    /// <param name="text">The search text.</param>
    /// <param name="expected">True when the search must find the virtual machine.</param>
    [Theory]
    [InlineData("", true)]
    [InlineData("server", true)]
    [InlineData("SERVER 01", true)]
    [InlineData("\"server 01\"", true)]
    [InlineData("\"server 02\"", false)]
    [InlineData("iis", true)]
    [InlineData("production", false)]
    [InlineData("pro", true)]
    [InlineData("lab", true)]
    [InlineData("name:iis", false)]
    [InlineData("notes:iis", true)]
    [InlineData("tag:pr", true)]
    [InlineData("tag:rod", false)]
    [InlineData("folder:lab", true)]
    [InlineData("in:customers", true)]
    [InlineData("state:on", true)]
    [InlineData("is:running", true)]
    [InlineData("is:off", false)]
    [InlineData("is:nonsense", false)]
    [InlineData("-is:off", true)]
    [InlineData("-web", false)]
    [InlineData("-tag:test", true)]
    [InlineData("web -tag:prod", false)]
    [InlineData("tag:", true)]
    [InlineData("http://x", false)]
    public void Matches_Syntax(string text, bool expected)
    {
        Assert.Equal(expected, LibraryQuery.Parse(text).Matches(Web, WebTags, "Lab / Customers"));
    }

    /// <summary>
    /// White space and terms without a value give the query that finds all.
    /// </summary>
    [Fact]
    public void Parse_EmptyGivesAll()
    {
        Assert.Same(LibraryQuery.All, LibraryQuery.Parse("   "));
        Assert.Same(LibraryQuery.All, LibraryQuery.Parse("tag: -"));
        Assert.False(LibraryQuery.Parse("x").IsEmpty);
    }

    /// <summary>
    /// A state prefix can select more than one group: "s" is "stopped", "suspended" and "saved".
    /// </summary>
    [Fact]
    public void State_PrefixSelectsGroups()
    {
        LibraryQuery query = LibraryQuery.Parse("is:s");
        Assert.True(query.Matches(new TestVm("1", "a", StateKind: LibraryStateKind.Off), Array.Empty<string>(), string.Empty));
        Assert.True(query.Matches(new TestVm("2", "b", StateKind: LibraryStateKind.Suspended), Array.Empty<string>(), string.Empty));
        Assert.False(query.Matches(new TestVm("3", "c", StateKind: LibraryStateKind.On), Array.Empty<string>(), string.Empty));
    }
}
