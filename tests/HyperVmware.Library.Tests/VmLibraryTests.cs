using HyperVmware.Library;
using Xunit;

namespace HyperVmware.Library.Tests;

/// <summary>
/// Tests of the folder and tag operations of <see cref="VmLibrary"/>.
/// </summary>
public sealed class VmLibraryTests
{
    /// <summary>
    /// A new folder gets a number when its parent has a folder with the same name.
    /// </summary>
    [Fact]
    public void CreateFolder_AddsNumberWhenNameIsInUse()
    {
        var library = new VmLibrary();
        LibraryFolder first = library.CreateFolder("Lab", null);
        LibraryFolder second = library.CreateFolder(" lab ", null);
        LibraryFolder child = library.CreateFolder("Lab", first.Id);

        Assert.Equal("Lab", first.Name);
        Assert.Equal("lab (2)", second.Name);
        Assert.Equal("Lab", child.Name);
        Assert.Equal("Lab / Lab", library.GetFolderPath(child.Id));
    }

    /// <summary>
    /// An empty folder name gives an error.
    /// </summary>
    [Fact]
    public void CreateFolder_RejectsEmptyName()
    {
        Assert.Throws<LibraryException>(() => new VmLibrary().CreateFolder("   ", null));
    }

    /// <summary>
    /// A rename to a name that a sibling has gives an error. A rename to a new name changes the path.
    /// </summary>
    [Fact]
    public void RenameFolder_RejectsSiblingNameAndUpdatesPath()
    {
        var library = new VmLibrary();
        LibraryFolder a = library.CreateFolder("A", null);
        library.CreateFolder("B", null);
        LibraryFolder child = library.CreateFolder("Child", a.Id);
        Assert.Equal("A / Child", library.GetFolderPath(child.Id));

        Assert.Throws<LibraryException>(() => library.RenameFolder(a.Id, "b"));
        library.RenameFolder(a.Id, "Alpha");

        Assert.Equal("Alpha / Child", library.GetFolderPath(child.Id));
    }

    /// <summary>
    /// A folder cannot move into itself or into a subfolder.
    /// </summary>
    [Fact]
    public void MoveFolder_RejectsLoops()
    {
        var library = new VmLibrary();
        LibraryFolder a = library.CreateFolder("A", null);
        LibraryFolder b = library.CreateFolder("B", a.Id);

        Assert.False(library.CanMoveFolder(a.Id, a.Id));
        Assert.False(library.CanMoveFolder(a.Id, b.Id));
        Assert.True(library.CanMoveFolder(b.Id, null));
        Assert.Throws<LibraryException>(() => library.MoveFolder(a.Id, b.Id));

        library.MoveFolder(b.Id, null);
        Assert.Null(library.FindFolder(b.Id)!.ParentId);
    }

    /// <summary>
    /// A deleted folder gives its subfolders and its virtual machines to its parent, with unique names.
    /// </summary>
    [Fact]
    public void DeleteFolder_MovesContentsToParent()
    {
        var library = new VmLibrary();
        LibraryFolder root = library.CreateFolder("Web", null);
        LibraryFolder outer = library.CreateFolder("Outer", null);
        LibraryFolder inner = library.CreateFolder("Web", outer.Id);
        library.MoveVm("vm1", outer.Id);
        library.MoveVm("vm2", inner.Id);

        library.DeleteFolder(outer.Id);

        Assert.Null(library.FindFolder(outer.Id));
        Assert.Null(library.GetFolderId("vm1"));
        Assert.Equal(inner.Id, library.GetFolderId("vm2"));
        Assert.Null(library.FindFolder(inner.Id)!.ParentId);
        Assert.Equal("Web (2)", library.FindFolder(inner.Id)!.Name);
        Assert.Equal("Web", library.FindFolder(root.Id)!.Name);
    }

    /// <summary>
    /// Tags are cleaned, sorted and unique. Add and remove ignore case.
    /// </summary>
    [Fact]
    public void Tags_AreNormalized()
    {
        var library = new VmLibrary();
        library.SetTags("vm1", new[] { " web ", "Prod", "WEB", "", "test   lab" });

        Assert.Equal(new[] { "Prod", "test lab", "web" }, library.GetTags("vm1"));
        Assert.False(library.AddTag("vm1", "prod"));
        Assert.True(library.AddTag("vm1", "dns"));
        library.RemoveTag("vm1", "PROD");
        Assert.Equal(new[] { "dns", "test lab", "web" }, library.GetTags("VM1"));
    }

    /// <summary>
    /// The Changed event occurs only when the data changes.
    /// </summary>
    [Fact]
    public void Changed_OccursOnlyForRealChanges()
    {
        var library = new VmLibrary();
        int count = 0;
        library.Changed += (_, _) => count++;

        LibraryFolder folder = library.CreateFolder("A", null);
        library.MoveVm("vm", folder.Id);
        library.MoveVm("vm", folder.Id);
        library.SetTags("vm", new[] { "x" });
        library.SetTags("vm", new[] { "x" });
        library.RenameFolder(folder.Id, "A");

        Assert.Equal(3, count);
    }

    /// <summary>
    /// The data round trip keeps all values, and the constructor repairs bad data.
    /// </summary>
    [Fact]
    public void Data_RoundTripAndRepair()
    {
        var data = new LibraryData
        {
            Folders =
            {
                new LibraryFolder { Id = "a", Name = "A", ParentId = "b" },
                new LibraryFolder { Id = "b", Name = "B", ParentId = "a" },
                new LibraryFolder { Id = "c", Name = "C", ParentId = "missing" },
                new LibraryFolder { Id = "d", Name = "  " },
            },
            VirtualMachines =
            {
                ["vm1"] = new LibraryEntry { FolderId = "c", Tags = { "x", "X" } },
                ["vm2"] = new LibraryEntry { FolderId = "missing" },
            },
        };

        var library = new VmLibrary(data);

        Assert.Equal(3, library.Folders.Count);
        Assert.Null(library.FindFolder("c")!.ParentId);
        Assert.True(library.FindFolder("a")!.ParentId is null || library.FindFolder("b")!.ParentId is null);
        Assert.Equal(new[] { "x" }, library.GetTags("vm1"));
        Assert.Null(library.GetFolderId("vm2"));

        LibraryData? copy = JsonLibraryStore.Deserialize(JsonLibraryStore.Serialize(library.ToData()));
        var again = new VmLibrary(copy);
        Assert.Equal("c", again.GetFolderId("VM1"));
        Assert.Equal(3, again.Folders.Count);
        Assert.False(again.ToData().VirtualMachines.ContainsKey("vm2"));
    }

    /// <summary>
    /// The folder tree lists each parent before its children, and siblings in name order.
    /// </summary>
    [Fact]
    public void GetFolderTree_IsInTreeOrder()
    {
        var library = new VmLibrary();
        LibraryFolder b = library.CreateFolder("B", null);
        LibraryFolder a = library.CreateFolder("A", null);
        library.CreateFolder("Z", a.Id);
        library.CreateFolder("Y", a.Id);

        var tree = library.GetFolderTree().Select(t => $"{t.Depth}:{t.Folder.Name}").ToArray();

        Assert.Equal(new[] { "0:A", "1:Y", "1:Z", "0:B" }, tree);
        Assert.NotNull(b);
    }

    /// <summary>
    /// ForgetVm removes the folder and the tags of a deleted virtual machine and raises Changed one time.
    /// </summary>
    [Fact]
    public void ForgetVm_RemovesFolderAndTags()
    {
        var library = new VmLibrary();
        LibraryFolder folder = library.CreateFolder("Lab", null);
        library.MoveVm("vm", folder.Id);
        library.SetTags("vm", new[] { "web" });
        int changes = 0;
        library.Changed += (_, _) => changes++;

        Assert.True(library.ForgetVm("VM"));
        Assert.Null(library.GetFolderId("vm"));
        Assert.Empty(library.GetTags("vm"));
        Assert.Equal(1, changes);

        Assert.False(library.ForgetVm("vm"));
        Assert.Equal(1, changes);
        Assert.NotNull(library.FindFolder(folder.Id));
    }

    /// <summary>
    /// Template mode is kept for a virtual machine with no folder and no tags, goes through the JSON text,
    /// and the entry is removed when template mode goes off.
    /// </summary>
    [Fact]
    public void TemplateMode_IsKeptAndStored()
    {
        var library = new VmLibrary();
        int changes = 0;
        library.Changed += (_, _) => changes++;

        Assert.True(library.SetTemplate("vm", true));
        Assert.False(library.SetTemplate("VM", true));
        Assert.True(library.IsTemplate("VM"));
        Assert.Equal(1, changes);

        LibraryData? copy = JsonLibraryStore.Deserialize(JsonLibraryStore.Serialize(library.ToData()));
        Assert.True(new VmLibrary(copy).IsTemplate("vm"));

        Assert.True(library.SetTemplate("vm", false));
        Assert.False(library.IsTemplate("vm"));
        Assert.Empty(library.ToData().VirtualMachines);
    }

    /// <summary>
    /// Data from an older version has no template value. The value is then false.
    /// </summary>
    [Fact]
    public void TemplateMode_IsOffInOlderData()
    {
        LibraryData? data = JsonLibraryStore.Deserialize("""{"Version":1,"VirtualMachines":{"vm":{"Tags":["web"]}}}""");

        var library = new VmLibrary(data);

        Assert.False(library.IsTemplate("vm"));
        Assert.Equal(new[] { "web" }, library.GetTags("vm"));
    }

    /// <summary>
    /// The JSON store writes a file and reads it back. A bad file gives null.
    /// </summary>
    [Fact]
    public void JsonStore_SavesAndLoads()
    {
        string folder = Path.Combine(Path.GetTempPath(), "hvlib-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new JsonLibraryStore(folder);
            var library = new VmLibrary();
            library.SetTags("vm", new[] { "web" });
            store.Save("Host:1", library.ToData());

            Assert.Equal(new[] { "web" }, new VmLibrary(store.Load("host:1")).GetTags("vm"));
            Assert.Null(store.Load("other"));

            File.WriteAllText(Directory.GetFiles(folder).Single(), "{ not json");
            Assert.Null(store.Load("host:1"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
