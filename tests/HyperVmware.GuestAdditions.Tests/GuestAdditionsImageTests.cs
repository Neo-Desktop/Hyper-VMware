using System.Text;
using DiscUtils.Iso9660;
using HyperVmware.GuestAdditions;

namespace HyperVmware.GuestAdditions.Tests;

/// <summary>
/// Tests for <see cref="GuestAdditionsImage"/>.
/// </summary>
public sealed class GuestAdditionsImageTests : IDisposable
{
    /// <summary>The extensions of the files that UNIX-like guests read. They must have only line feeds.</summary>
    private static readonly string[] UnixExtensions = { ".sh", ".py", ".service", ".openrc" };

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
            if (UnixExtensions.Any(e => file.Path.EndsWith(e, StringComparison.Ordinal)))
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
    /// Makes sure that the files of a vmguest.iso go into the legacy folder, without ISO version suffixes.
    /// </summary>
    [Fact]
    public void WithLegacyWindows_AddsVmguestFilesUnderLegacyFolder()
    {
        string vmguest = WriteIso("vmguest.iso", ("support\\x86\\setup.exe", "x86"), ("support\\amd64\\setup.exe", "x64"), ("readme.txt", "r"));

        GuestAdditionsImage image = GuestAdditionsImage.Default.WithLegacyWindows(vmguest);

        Assert.False(GuestAdditionsImage.Default.HasLegacyWindows);
        Assert.True(image.HasLegacyWindows);
        Assert.NotEqual(GuestAdditionsImage.Default.Version, image.Version);
        PayloadFile setup = Assert.Single(image.Files, f => f.Path.Equals("windows/legacy/support/x86/setup.exe", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("x86", Encoding.UTF8.GetString(setup.Content));
        Assert.Equal(GuestAdditionsImage.Default.Files.Count + 3, image.Files.Count);
        Assert.DoesNotContain(image.Files, f => f.Path.Contains(';'));
    }

    /// <summary>
    /// Makes sure that an ISO without the integration services installer is refused.
    /// </summary>
    [Fact]
    public void WithLegacyWindows_RejectsIsoWithoutInstaller()
    {
        string other = WriteIso("other.iso", ("readme.txt", "not vmguest"));

        Assert.Throws<InvalidDataException>(() => GuestAdditionsImage.Default.WithLegacyWindows(other));
    }

    /// <summary>
    /// Makes sure that a file that is not an ISO image is refused.
    /// </summary>
    [Fact]
    public void WithLegacyWindows_RejectsNonIsoFile()
    {
        Directory.CreateDirectory(_workDir);
        string path = Path.Combine(_workDir, "fake.iso");
        System.IO.File.WriteAllBytes(path, new byte[64 * 1024]);

        Assert.Throws<InvalidDataException>(() => GuestAdditionsImage.Default.WithLegacyWindows(path));
    }

    /// <summary>
    /// Writes a small ISO image to the temporary directory of the test.
    /// </summary>
    /// <param name="name">The file name.</param>
    /// <param name="files">The paths (with backslashes) and the text of the files.</param>
    /// <returns>The full path of the image.</returns>
    private string WriteIso(string name, params (string Path, string Text)[] files)
    {
        Directory.CreateDirectory(_workDir);
        var builder = new CDBuilder { UseJoliet = true, VolumeIdentifier = "TEST" };
        foreach ((string path, string text) in files)
        {
            builder.AddFile(path, Encoding.UTF8.GetBytes(text));
        }

        string target = Path.Combine(_workDir, name);
        using FileStream stream = System.IO.File.Create(target);
        builder.Build(stream);
        return target;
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
