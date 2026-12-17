using System.Text;
using DiscUtils.Iso9660;
using HyperVmware.GuestAdditions;

namespace HyperVmware.GuestAdditions.Tests;

/// <summary>
/// Tests for <see cref="GuestAdditionsImage"/>.
/// </summary>
public sealed class GuestAdditionsImageTests : IDisposable
{
    private readonly string _workDir = Path.Combine(Path.GetTempPath(), "hvmw-ga-tests-" + Guid.NewGuid().ToString("N"));

    /// <summary>
    /// Deletes the temporary directory of the test.
    /// </summary>
    public void Dispose()
    {
        if (Directory.Exists(_workDir))
        {
            Directory.Delete(_workDir, recursive: true);
        }
    }

    /// <summary>
    /// Makes sure that the embedded image has the entry points for each operating system family.
    /// </summary>
    [Theory]
    [InlineData("setup.cmd")]
    [InlineData("autorun.inf")]
    [InlineData("README.TXT")]
    [InlineData("install.sh")]
    [InlineData("common.sh")]
    [InlineData("windows/install.ps1")]
    [InlineData("linux/install.sh")]
    [InlineData("freebsd/install.sh")]
    [InlineData("solaris/install.sh")]
    public void DefaultImage_ContainsEntryPoint(string path)
    {
        Assert.Contains(GuestAdditionsImage.Default.Files, f => f.Path == path);
    }

    /// <summary>
    /// Makes sure that the embedded image has the same files as the guest-additions folder of the repository.
    /// </summary>
    [Fact]
    public void DefaultImage_MatchesRepositoryFolder()
    {
        string root = FindPayloadFolder();
        var expected = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();

        var actual = GuestAdditionsImage.Default.Files.Select(f => f.Path).ToList();

        Assert.Equal(expected, actual);
    }

    /// <summary>
    /// Makes sure that shell scripts have UNIX line endings and Windows files have Windows line endings.
    /// A wrong line ending stops the script on the guest.
    /// </summary>
    [Fact]
    public void DefaultImage_FilesHaveCorrectLineEndings()
    {
        foreach (PayloadFile file in GuestAdditionsImage.Default.Files)
        {
            string text = Encoding.UTF8.GetString(file.Content);
            if (file.Path.EndsWith(".sh", StringComparison.Ordinal))
            {
                Assert.False(text.Contains('\r'), $"{file.Path} contains a carriage return.");
            }
            else
            {
                int lineFeeds = text.Count(c => c == '\n');
                int windowsBreaks = text.Split("\r\n").Length - 1;
                Assert.True(lineFeeds == windowsBreaks, $"{file.Path} has line feeds without a carriage return.");
            }
        }
    }

    /// <summary>
    /// Makes sure that the ISO has the volume label and each file with the same bytes.
    /// </summary>
    [Fact]
    public void WriteTo_ProducesReadableIsoWithAllFiles()
    {
        GuestAdditionsImage image = GuestAdditionsImage.Default;
        using var output = new MemoryStream();
        image.WriteTo(output);
        byte[] bytes = output.ToArray();

        using (var plain = new CDReader(new MemoryStream(bytes), joliet: false))
        {
            Assert.Equal(GuestAdditionsImage.VolumeLabel, plain.VolumeLabel);
        }

        using var reader = new CDReader(new MemoryStream(bytes), joliet: true);
        Assert.Equal(GuestAdditionsImage.VolumeLabel, reader.VolumeLabel);

        foreach (PayloadFile file in image.Files)
        {
            string isoPath = file.Path.Replace('/', '\\');
            Assert.True(reader.FileExists(isoPath), $"{file.Path} is not on the ISO.");
            using Stream content = reader.OpenFile(isoPath, FileMode.Open);
            using var copy = new MemoryStream();
            content.CopyTo(copy);
            Assert.Equal(file.Content, copy.ToArray());
        }
    }

    /// <summary>
    /// Makes sure that the label has exactly 16 characters. A shorter label gets wrong padding in the Joliet descriptor.
    /// </summary>
    [Fact]
    public void VolumeLabel_HasJolietLength()
    {
        Assert.Equal(16, GuestAdditionsImage.VolumeLabel.Length);
    }

    /// <summary>
    /// Makes sure that the version is the same for the same files, and changes when one byte changes.
    /// </summary>
    [Fact]
    public void Version_DependsOnContentOnly()
    {
        var a = new GuestAdditionsImage(new[] { File("a.txt", "one"), File("b/c.txt", "two") });
        var sameInOtherOrder = new GuestAdditionsImage(new[] { File("b/c.txt", "two"), File("a.txt", "one") });
        var changed = new GuestAdditionsImage(new[] { File("a.txt", "one"), File("b/c.txt", "twO") });

        Assert.Matches("^[0-9a-f]{12}$", a.Version);
        Assert.Equal(a.Version, sameInOtherOrder.Version);
        Assert.NotEqual(a.Version, changed.Version);
        Assert.Equal($"HyperVmware-GuestAdditions-{a.Version}.iso", a.FileName);
    }

    /// <summary>
    /// Makes sure that EnsureBuilt writes the image one time, then uses the file that is there.
    /// </summary>
    [Fact]
    public void EnsureBuilt_WritesOnceAndLeavesNoTemporaryFiles()
    {
        var image = new GuestAdditionsImage(new[] { File("readme.txt", "hello") });

        string first = image.EnsureBuilt(_workDir);
        DateTime written = System.IO.File.GetLastWriteTimeUtc(first);
        string second = image.EnsureBuilt(_workDir);

        Assert.Equal(first, second);
        Assert.Equal(written, System.IO.File.GetLastWriteTimeUtc(second));
        Assert.Equal(Path.Combine(_workDir, image.FileName), first);
        Assert.Single(Directory.GetFiles(_workDir));
    }

    /// <summary>
    /// Makes sure that a list with two files at the same path is refused.
    /// </summary>
    [Fact]
    public void Constructor_RejectsDuplicatePaths()
    {
        Assert.Throws<ArgumentException>(() => new GuestAdditionsImage(new[] { File("a.txt", "1"), File("A.TXT", "2") }));
    }

    /// <summary>
    /// Makes sure that an empty list is refused.
    /// </summary>
    [Fact]
    public void Constructor_RejectsEmptyList()
    {
        Assert.Throws<ArgumentException>(() => new GuestAdditionsImage(Array.Empty<PayloadFile>()));
    }

    /// <summary>
    /// Makes a payload file from text.
    /// </summary>
    /// <param name="path">The path on the CD.</param>
    /// <param name="text">The text of the file.</param>
    /// <returns>The payload file.</returns>
    private static PayloadFile File(string path, string text) => new(path, Encoding.UTF8.GetBytes(text));

    /// <summary>
    /// Finds the guest-additions folder of the repository. The search starts at the test output folder and goes up.
    /// </summary>
    /// <returns>The full path of the folder.</returns>
    private static string FindPayloadFolder()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "guest-additions");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("The guest-additions folder was not found.");
    }
}
