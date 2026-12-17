using System.Collections.ObjectModel;
using System.Collections.Specialized;
using HyperVmware.Library;
using Xunit;

namespace HyperVmware.Library.Tests;

/// <summary>
/// Tests of the tree layout and of <see cref="CollectionSync"/>.
/// </summary>
public sealed class LibraryLayoutTests
{
    /// <summary>
    /// Without a search, all folders are visible (also empty ones) and each virtual machine is in its folder.
    /// </summary>
    [Fact]
    public void Build_WithoutSearch_ShowsAllFolders()
    {
        (VmLibrary library, TestVm[] vms, string lab, string web, string empty) = Sample();

        var layout = LibraryLayout<TestVm>.Build(library, vms, LibraryQuery.All);

        Assert.Equal(new[] { empty, lab }, layout.GetChildFolders(null));
        Assert.Equal(new[] { web }, layout.GetChildFolders(lab));
        Assert.Equal(new[] { "dc" }, layout.GetVms(null).Select(v => v.Name));
        Assert.Equal(new[] { "web1", "web2" }, layout.GetVms(web).Select(v => v.Name));
        Assert.Equal(new[] { "test" }, layout.GetVms(lab).Select(v => v.Name));
        Assert.Equal(4, layout.MatchCount);
        Assert.Equal(new[] { "prod:2", "web:2" }, layout.Tags.Select(t => $"{t.Tag}:{t.Vms.Count}"));
    }

    /// <summary>
    /// With a search, only the folders on the path to a found virtual machine are visible.
    /// </summary>
    [Fact]
    public void Build_WithSearch_ShowsOnlyFoldersWithMatches()
    {
        (VmLibrary library, TestVm[] vms, string lab, string web, _) = Sample();

        var layout = LibraryLayout<TestVm>.Build(library, vms, LibraryQuery.Parse("web2"));

        Assert.Equal(new[] { lab }, layout.GetChildFolders(null));
        Assert.Equal(new[] { web }, layout.GetChildFolders(lab));
        Assert.Empty(layout.GetVms(null));
        Assert.Empty(layout.GetVms(lab));
        Assert.Equal(new[] { "web2" }, layout.GetVms(web).Select(v => v.Name));
        Assert.Equal(1, layout.MatchCount);
    }

    /// <summary>
    /// A plain search term finds the virtual machines in a folder with that name.
    /// </summary>
    [Fact]
    public void Build_FolderNameFindsItsVms()
    {
        (VmLibrary library, TestVm[] vms, _, string web, _) = Sample();

        var layout = LibraryLayout<TestVm>.Build(library, vms, LibraryQuery.Parse("folder:web"));

        Assert.Equal(new[] { "web1", "web2" }, layout.GetVms(web).Select(v => v.Name));
        Assert.Equal(2, layout.MatchCount);
    }

    /// <summary>
    /// CollectionSync changes a collection to the new order and keeps the items that stay.
    /// </summary>
    [Fact]
    public void CollectionSync_ReordersInsertsAndRemoves()
    {
        string a = "a", b = "b", c = "c", d = "d";
        var target = new ObservableCollection<string>(new[] { a, b, c });
        int events = 0;
        target.CollectionChanged += (_, _) => events++;

        Assert.False(CollectionSync.Apply(target, new[] { a, b, c }));
        Assert.Equal(0, events);

        Assert.True(CollectionSync.Apply(target, new[] { c, d, a }));
        Assert.Equal(new[] { c, d, a }, target);
    }

    /// <summary>
    /// CollectionSync sends a move, not a remove and an insert, when an item changes place.
    /// </summary>
    [Fact]
    public void CollectionSync_UsesMove()
    {
        string a = "a", b = "b";
        var target = new ObservableCollection<string>(new[] { a, b });
        var actions = new List<NotifyCollectionChangedAction>();
        target.CollectionChanged += (_, e) => actions.Add(e.Action);

        CollectionSync.Apply(target, new[] { b, a });

        Assert.Equal(new[] { NotifyCollectionChangedAction.Move }, actions);
    }

    /// <summary>
    /// When one item goes from the start to the end (a rename), CollectionSync sends one move only.
    /// </summary>
    [Fact]
    public void CollectionSync_OneRenamedItemIsOneMove()
    {
        var items = Enumerable.Range(0, 100).Select(i => i.ToString()).ToList();
        var target = new ObservableCollection<string>(items);
        int events = 0;
        target.CollectionChanged += (_, _) => events++;

        CollectionSync.Apply(target, items.Skip(1).Append(items[0]).ToList());

        Assert.Equal(1, events);
        Assert.Equal(items.Skip(1).Append(items[0]), target);
    }

    /// <summary>
    /// For random changes, the result is always the new list.
    /// </summary>
    [Fact]
    public void CollectionSync_RandomChangesGiveDesiredList()
    {
        var random = new Random(7);
        var pool = Enumerable.Range(0, 40).Select(i => "item" + i).ToList();
        for (int round = 0; round < 2000; round++)
        {
            var target = new ObservableCollection<string>(pool.Where(_ => random.Next(2) == 0).OrderBy(_ => random.Next()));
            var desired = pool.Where(_ => random.Next(2) == 0).OrderBy(_ => random.Next()).ToList();

            CollectionSync.Apply(target, desired);

            Assert.Equal(desired, target);
        }
    }

    /// <summary>
    /// Makes a sample library: "Empty" and "Lab / Web" folders, with four virtual machines.
    /// </summary>
    /// <returns>The library, the virtual machines and the folder identifiers.</returns>
    private static (VmLibrary Library, TestVm[] Vms, string Lab, string Web, string Empty) Sample()
    {
        var library = new VmLibrary();
        string lab = library.CreateFolder("Lab", null).Id;
        string web = library.CreateFolder("Web", lab).Id;
        string empty = library.CreateFolder("Empty", null).Id;
        TestVm[] vms =
        {
            new("1", "dc"),
            new("2", "test"),
            new("3", "web1"),
            new("4", "web2"),
        };
        library.MoveVm("2", lab);
        library.MoveVm("3", web);
        library.MoveVm("4", web);
        library.SetTags("3", new[] { "web", "prod" });
        library.SetTags("4", new[] { "web", "prod" });
        return (library, vms, lab, web, empty);
    }
}
