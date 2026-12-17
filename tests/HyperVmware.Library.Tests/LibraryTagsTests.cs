using HyperVmware.Library;
using Xunit;

namespace HyperVmware.Library.Tests;

/// <summary>
/// Tests of the tag text rules.
/// </summary>
public sealed class LibraryTagsTests
{
    /// <summary>
    /// Commas and semicolons separate tags. Format gives text that Parse reads back.
    /// </summary>
    [Fact]
    public void ParseAndFormat_RoundTrip()
    {
        IReadOnlyList<string> tags = LibraryTags.Parse("web, prod;  ; Test\tLab ,web");

        Assert.Equal(new[] { "prod", "Test Lab", "web" }, tags);
        Assert.Equal(tags, LibraryTags.Parse(LibraryTags.Format(tags)));
        Assert.Empty(LibraryTags.Parse("  "));
    }

    /// <summary>
    /// A long tag is cut to the maximum length.
    /// </summary>
    [Fact]
    public void Clean_CutsLongTags()
    {
        Assert.Equal(LibraryTags.MaxLength, LibraryTags.Clean(new string('x', 100)).Length);
        Assert.Equal(string.Empty, LibraryTags.Clean(null));
    }
}
