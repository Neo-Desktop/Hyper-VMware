using System.Net.Sockets;

namespace HyperVmware.Sharing.Tests;

/// <summary>
/// Tests for the shared folder rules, the names, the settings store and the socket address.
/// </summary>
public sealed class SharingSettingsTests : IDisposable
{
    private readonly TempFolder _folder = new();

    /// <summary>Deletes the temporary folder.</summary>
    public void Dispose() => _folder.Dispose();

    /// <summary>Name rules.</summary>
    [Theory]
    [InlineData("Projects", true)]
    [InlineData("My Files-2_v.1", true)]
    [InlineData("", false)]
    [InlineData(" lead", false)]
    [InlineData("trail.", false)]
    [InlineData("a/b", false)]
    [InlineData("naïve", false)]
    [InlineData("123456789012345678901234567890123", false)]
    public void IsValidName(string name, bool valid)
    {
        Assert.Equal(valid, SharingRules.IsValidName(name));
    }

    /// <summary>Duplicate names and relative paths are problems.</summary>
    [Fact]
    public void Validate_FindsProblems()
    {
        string full = Path.GetFullPath(_folder.Path);
        var problems = SharingRules.Validate(new[]
        {
            new SharedFolder("A", full),
            new SharedFolder("a", full),
            new SharedFolder("B", "relative"),
        });
        Assert.Equal(2, problems.Count);
    }

    /// <summary>Suggested names come from the folder and are unique.</summary>
    [Theory]
    [InlineData("/data/Projects", "Projects")]
    [InlineData("/data/Projects/", "Projects 2")]
    [InlineData("/data/Fotos (2024)", "Fotos _2024_")]
    public void SuggestName(string path, string expected)
    {
        Assert.Equal(expected, SharingRules.SuggestName(path, expected == "Projects 2" ? new[] { "projects" } : Array.Empty<string>()));
    }

    /// <summary>Account and share names fit the Windows limits and identify the virtual machine.</summary>
    [Fact]
    public void Naming()
    {
        var vm = Guid.Parse("0123abcd-2b7a-4e43-9b53-0b8a7c1e5a11");
        Assert.Equal("hvm_0123abcd2b7a4e43", ShareNaming.AccountName(vm));
        Assert.True(ShareNaming.AccountName(vm).Length <= 20);
        Assert.Equal("HVM-0123abcd-My_Files$", ShareNaming.ShareName(vm, "My Files"));
    }

    /// <summary>The store keeps settings across instances, and default settings remove the entry.</summary>
    [Fact]
    public void Store_RoundTrip()
    {
        var vm = Guid.NewGuid();
        var settings = new VmSharingSettings
        {
            SharedFoldersEnabled = true,
            Folders = new[] { new SharedFolder("Projects", Path.GetFullPath(_folder.Path), ReadOnly: true) },
        };

        var store = new SharingSettingsStore(_folder.Path, "HOST-1");
        int changes = 0;
        store.Changed += (_, _) => changes++;
        store.Set(vm, settings);
        store.Set(vm, settings with { });

        var reloaded = new SharingSettingsStore(_folder.Path, "host-1");
        Assert.Equal(settings, reloaded.Get(vm));
        Assert.Equal(1, changes);
        Assert.Single(reloaded.ActiveFoldersOf(vm));

        reloaded.Set(vm, VmSharingSettings.Default);
        Assert.Empty(new SharingSettingsStore(_folder.Path, "host-1").GetVmIds());
    }

    /// <summary>A damaged file gives empty settings.</summary>
    [Fact]
    public void Store_DamagedFile_IsEmpty()
    {
        var store = new SharingSettingsStore(_folder.Path, "h");
        File.WriteAllText(store.FilePath, "{ not json");
        Assert.Equal(VmSharingSettings.Default, store.Get(Guid.NewGuid()));
    }

    /// <summary>The service GUID follows the Linux vsock template, so Linux guests can connect.</summary>
    [Fact]
    public void ServiceId_UsesVsockTemplate()
    {
        Assert.Equal(Guid.Parse("48564d57-facb-11e6-bd58-64006a7986d3"), HvSocket.ServiceId);
    }

    /// <summary>The socket address has the SOCKADDR_HV layout and round-trips.</summary>
    [Fact]
    public void EndPoint_RoundTrip()
    {
        var endPoint = new HvSocketEndPoint(Guid.NewGuid(), HvSocket.ServiceId);
        byte[] bytes = new byte[HvSocketEndPoint.Size];
        endPoint.WriteTo(bytes);

        Assert.Equal(new byte[] { 34, 0, 0, 0 }, bytes[..4]);
        Assert.Equal(endPoint.VmId.ToByteArray(), bytes[4..20]);
        Assert.Equal(endPoint, HvSocketEndPoint.ReadFrom(bytes));
        Assert.Equal((AddressFamily)34, endPoint.AddressFamily);
    }
}

/// <summary>Test helpers for <see cref="SharingSettingsStore"/>.</summary>
internal static class StoreTestExtensions
{
    /// <summary>Gives the active folders of a virtual machine.</summary>
    /// <param name="store">The store.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The active folders.</returns>
    public static IEnumerable<SharedFolder> ActiveFoldersOf(this SharingSettingsStore store, Guid vmId) => store.Get(vmId).ActiveFolders;
}
