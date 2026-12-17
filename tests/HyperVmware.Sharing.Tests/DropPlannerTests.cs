namespace HyperVmware.Sharing.Tests;

/// <summary>
/// Tests for <see cref="DropPlanner"/>.
/// </summary>
public sealed class DropPlannerTests : IDisposable
{
    private readonly TempFolder _folder = new();

    /// <summary>Deletes the temporary folder.</summary>
    public void Dispose() => _folder.Dispose();

    /// <summary>A file and a folder expand to single files with guest paths.</summary>
    [Fact]
    public void Plan_ExpandsFolders()
    {
        string file = _folder.Write("note.txt", "1");
        _folder.Write("dir/a.txt", "22");
        _folder.Write("dir/sub/b.txt", "333");

        var plan = DropPlanner.Plan(new[] { file, Path.Combine(_folder.Path, "dir") }, @"C:\Users\Public\Desktop", GuestPathStyle.Windows);

        Assert.Equal(3, plan.Count);
        Assert.Equal(@"C:\Users\Public\Desktop\note.txt", plan[0].GuestPath);
        Assert.Contains(plan, i => i.GuestPath == @"C:\Users\Public\Desktop\dir\a.txt" && i.Size == 2);
        Assert.Contains(plan, i => i.GuestPath == @"C:\Users\Public\Desktop\dir\sub\b.txt" && i.Size == 3);
    }

    /// <summary>Missing paths are skipped.</summary>
    [Fact]
    public void Plan_SkipsMissing()
    {
        Assert.Empty(DropPlanner.Plan(new[] { Path.Combine(_folder.Path, "nothing") }, "/tmp", GuestPathStyle.Posix));
    }

    /// <summary>A drop over the limit is refused.</summary>
    [Fact]
    public void Plan_RefusesTooManyFiles()
    {
        for (int i = 0; i < 5; i++)
        {
            _folder.Write($"many/{i}.txt", "x");
        }

        Assert.Throws<InvalidOperationException>(() =>
            DropPlanner.Plan(new[] { Path.Combine(_folder.Path, "many") }, "/tmp", GuestPathStyle.Posix, maxFiles: 4));
    }

    /// <summary>Guest paths use the separator of the guest.</summary>
    [Theory]
    [InlineData("/home/u/Desktop/", GuestPathStyle.Posix, "a\\b.txt", "/home/u/Desktop/a/b.txt")]
    [InlineData("/", GuestPathStyle.Posix, "x", "/x")]
    [InlineData(@"D:\", GuestPathStyle.Windows, "a/b.txt", @"D:\a\b.txt")]
    public void JoinGuest_UsesGuestSeparator(string folder, GuestPathStyle style, string part, string expected)
    {
        Assert.Equal(expected, DropPlanner.JoinGuest(folder, style, part));
    }
}

/// <summary>
/// Tests for <see cref="DropTarget"/>.
/// </summary>
public sealed class DropTargetTests
{
    /// <summary>The agent folder comes first, then the default for the operating system.</summary>
    [Theory]
    [InlineData("windows", @"C:\Users\ana\Desktop", null, @"C:\Users\ana\Desktop", GuestPathStyle.Windows)]
    [InlineData("windows", "relative", null, DropTarget.WindowsDefaultFolder, GuestPathStyle.Windows)]
    [InlineData("linux", "/home/ana/Desktop", "Windows 11", "/home/ana/Desktop", GuestPathStyle.Posix)]
    [InlineData(null, null, "Ubuntu 24.04 LTS", DropTarget.PosixDefaultFolder, GuestPathStyle.Posix)]
    [InlineData(null, null, "Windows Server 2022 Datacenter", DropTarget.WindowsDefaultFolder, GuestPathStyle.Windows)]
    [InlineData(null, null, null, DropTarget.WindowsDefaultFolder, GuestPathStyle.Windows)]
    public void Resolve(string? agentOs, string? agentFolder, string? kvpOs, string folder, GuestPathStyle style)
    {
        var agent = agentOs is null ? null : new Protocol.GuestAgentInfo(agentOs, null, null, agentFolder, null);
        Assert.Equal(new DropTarget(folder, style), DropTarget.Resolve(agent, kvpOs));
    }
}

/// <summary>
/// Tests for <see cref="KvpItems"/>.
/// </summary>
public sealed class KvpItemsTests
{
    /// <summary>The value of a named item is found. Damaged items are skipped.</summary>
    [Fact]
    public void Find_ReadsCimXml()
    {
        static string Item(string name, string data) =>
            "<INSTANCE CLASSNAME=\"Msvm_KvpExchangeDataItem\">"
            + $"<PROPERTY NAME=\"Data\" TYPE=\"string\"><VALUE>{data}</VALUE></PROPERTY>"
            + $"<PROPERTY NAME=\"Name\" TYPE=\"string\"><VALUE>{name}</VALUE></PROPERTY>"
            + "<PROPERTY NAME=\"Source\" TYPE=\"uint16\"><VALUE>2</VALUE></PROPERTY></INSTANCE>";

        var items = new[] { "<broken", Item("FullyQualifiedDomainName", "vm1"), Item("OSName", "Windows 10 Pro") };
        Assert.Equal("Windows 10 Pro", KvpItems.Find(items, KvpItems.OsName));
        Assert.Null(KvpItems.Find(items, "OSVersion"));
    }
}
