using HyperVmware.Models.Snapshots;
using HyperVmware.Services.Snapshots;
using Xunit;

namespace HyperVmware.AutoProtect.Tests;

/// <summary>
/// Tests of <see cref="AutoProtectStore"/>, which keeps one JSON file for each virtual machine.
/// </summary>
public sealed class AutoProtectStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hvm-autoprotect-" + Guid.NewGuid().ToString("N"));

    /// <summary>Deletes the test folder.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    /// <summary>A missing file gives the default settings.</summary>
    [Fact]
    public void MissingFileGivesOff()
    {
        Assert.Equal(AutoProtectSettings.Off, new AutoProtectStore(_root).Load("host", Guid.NewGuid().ToString()));
    }

    /// <summary>The settings come back after a save, also with a host name in other case and a GUID in lower case.</summary>
    [Fact]
    public void SaveAndLoadRoundTrip()
    {
        string id = Guid.NewGuid().ToString().ToUpperInvariant();
        var settings = new AutoProtectSettings { Enabled = true, Interval = AutoProtectInterval.HalfHourly, MaxSnapshots = 12 };
        Assert.True(new AutoProtectStore(_root).Save("HV-01", id, settings));
        Assert.Equal(settings, new AutoProtectStore(_root).Load("hv-01", id.ToLowerInvariant()));
        Assert.Contains("halfHourly", File.ReadAllText(Directory.GetFiles(_root, "*.json", SearchOption.AllDirectories).Single()), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A damaged file gives the default settings.</summary>
    [Fact]
    public void DamagedFileGivesOff()
    {
        string id = Guid.NewGuid().ToString().ToUpperInvariant();
        var store = new AutoProtectStore(_root);
        store.Save("h", id, new AutoProtectSettings { Enabled = true });
        File.WriteAllText(Directory.GetFiles(_root, "*.json", SearchOption.AllDirectories).Single(), "{ not json");
        Assert.Equal(AutoProtectSettings.Off, store.Load("h", id));
    }

    /// <summary>The memory store keeps the settings for each host and virtual machine.</summary>
    [Fact]
    public void MemoryStoreKeepsEachVm()
    {
        var store = new MemoryAutoProtectStore();
        string a = Guid.NewGuid().ToString();
        store.Save("H", a, new AutoProtectSettings { Enabled = true });
        Assert.True(store.Load("h", a.ToUpperInvariant()).Enabled);
        Assert.False(store.Load("other", a).Enabled);
    }
}
