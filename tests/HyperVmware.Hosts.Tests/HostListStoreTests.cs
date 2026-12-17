using HyperVmware.Services.Hosts;
using Xunit;

namespace HyperVmware.Hosts.Tests;

/// <summary>
/// Tests for the saved host list file.
/// </summary>
public sealed class HostListStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "hvm-hosts-" + Guid.NewGuid().ToString("N"));

    /// <summary>
    /// Deletes the temporary folder of the test.
    /// </summary>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>
    /// Makes sure that a missing file gives an empty list.
    /// </summary>
    [Fact]
    public void MissingFileGivesEmptyList()
    {
        Assert.Empty(new HostListStore(Path.Combine(_folder, "none.json")).Load());
    }

    /// <summary>
    /// Makes sure that a saved list reads back in the same order, and that the folder is made.
    /// </summary>
    [Fact]
    public void SaveThenLoadKeepsOrder()
    {
        var store = new HostListStore(Path.Combine(_folder, "sub", "hosts.json"));
        Assert.True(store.Save(new[] { new SavedHost("localhost"), new SavedHost("hv-02", @"LAB\admin"), new SavedHost("hv-01") }));

        IReadOnlyList<SavedHost> list = store.Load();
        Assert.Equal(new[] { "localhost", "hv-02", "hv-01" }, list.Select(h => h.Host));
        Assert.Equal(@"LAB\admin", list[1].UserName);
        Assert.Null(list[0].UserName);
    }

    /// <summary>
    /// Makes sure that the file does not have a password field.
    /// </summary>
    [Fact]
    public void FileHasNoPassword()
    {
        var store = new HostListStore(Path.Combine(_folder, "hosts.json"));
        store.Save(new[] { new SavedHost("hv-02", "admin") });
        string text = File.ReadAllText(store.FilePath);
        Assert.DoesNotContain("password", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"host\"", text);
    }

    /// <summary>
    /// Makes sure that empty names and second names of the same host are removed.
    /// </summary>
    [Fact]
    public void DuplicatesAndEmptyNamesAreRemoved()
    {
        var store = new HostListStore(Path.Combine(_folder, "hosts.json"));
        store.Save(new[] { new SavedHost(" HV-01 ", " "), new SavedHost(""), new SavedHost("hv-01", "other"), new SavedHost("."), new SavedHost("localhost") });

        IReadOnlyList<SavedHost> list = store.Load();
        Assert.Equal(2, list.Count);
        Assert.Equal("HV-01", list[0].Host);
        Assert.Null(list[0].UserName);
        Assert.Equal(".", list[1].Host);
    }

    /// <summary>
    /// Makes sure that a damaged file gives an empty list and does not stop the application.
    /// </summary>
    [Fact]
    public void DamagedFileGivesEmptyList()
    {
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, "hosts.json");
        File.WriteAllText(path, "{ not json");
        Assert.Empty(new HostListStore(path).Load());
    }
}
