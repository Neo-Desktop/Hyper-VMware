namespace HyperVmware.Sharing.Tests;

/// <summary>
/// Tests for the path rules of <see cref="ReceivedFileWriter"/>.
/// </summary>
public sealed class ReceivedFileWriterTests : IDisposable
{
    private readonly TempFolder _folder = new();

    /// <summary>Deletes the temporary folder.</summary>
    public void Dispose() => _folder.Dispose();

    /// <summary>Unsafe characters and device names change, and both separators split the path.</summary>
    [Theory]
    [InlineData("a/b\\c.txt", new[] { "a", "b", "c.txt" })]
    [InlineData("./x//y.txt", new[] { "x", "y.txt" })]
    [InlineData("what?.txt", new[] { "what_.txt" })]
    [InlineData("CON.txt", new[] { "_CON.txt" })]
    [InlineData("lpt1", new[] { "_lpt1" })]
    [InlineData("trailing. ", new[] { "trailing" })]
    [InlineData("x/a:b", new[] { "x", "a_b" })]
    public void SanitizePath_MakesSafeParts(string input, string[] expected)
    {
        Assert.Equal(expected, ReceivedFileWriter.SanitizePath(input));
    }

    /// <summary>Paths that leave the folder are refused.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("../a")]
    [InlineData("a/../../b")]
    [InlineData("/abs")]
    [InlineData("\\\\server\\share")]
    [InlineData("C:\\Windows")]
    [InlineData("./.")]
    public void SanitizePath_RefusesEscape(string input)
    {
        Assert.Throws<InvalidDataException>(() => ReceivedFileWriter.SanitizePath(input));
    }

    /// <summary>A name in use gets a number. All files of one folder go to the same new folder.</summary>
    [Fact]
    public void ResolvePath_KeepsFolderTogether()
    {
        _folder.Write("report.txt", "old");
        _folder.Write("photos/1.jpg", "old");
        var writer = new ReceivedFileWriter(_folder.Path);

        Assert.Equal(Path.Combine(_folder.Path, "report (2).txt"), writer.ResolvePath("report.txt"));
        Assert.Equal(Path.Combine(_folder.Path, "photos (2)", "1.jpg"), writer.ResolvePath("photos/1.jpg"));
        Assert.Equal(Path.Combine(_folder.Path, "photos (2)", "sub", "2.jpg"), writer.ResolvePath("photos/sub/2.jpg"));
    }

    /// <summary>A very long name is cut, and the extension stays.</summary>
    [Fact]
    public void SanitizePath_CutsLongName()
    {
        string name = new string('a', 400) + ".txt";
        string part = Assert.Single(ReceivedFileWriter.SanitizePath(name));
        Assert.Equal(200, part.Length);
        Assert.EndsWith(".txt", part);
    }
}
