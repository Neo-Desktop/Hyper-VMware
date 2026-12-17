using HyperVmware.Models.Snapshots;
using HyperVmware.Services;
using HyperVmware.Services.Snapshots;

namespace HyperVmware.Tests.Snapshots;

/// <summary>
/// Tests for <see cref="DemoSnapshotService"/> and the checks in <see cref="SnapshotServiceBase"/>.
/// The demo service must change the tree as Hyper-V does, because the UI tests use it.
/// </summary>
public class DemoSnapshotServiceTests
{
    private const string VmId = "6F1D3C1E-2B7A-4E43-9B53-0B8A7C1E5A11";

    private readonly DemoSnapshotService _service = new(TimeSpan.Zero, seed: false);

    /// <summary>
    /// Makes sure that each new checkpoint becomes the child of the current checkpoint and then the current checkpoint.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Take_AddsChildOfCurrent()
    {
        string a = await _service.TakeAsync(VmId, "  A  ", "first");
        string b = await _service.TakeAsync(VmId, "B", string.Empty);

        VmSnapshotList list = await _service.GetSnapshotsAsync(VmId);
        Assert.Equal(b, list.CurrentSnapshotId);
        Assert.Equal(a, list.Snapshots.Single(s => s.Id == b).ParentId);
        Assert.Equal("A", list.Snapshots.Single(s => s.Id == a).Name);
    }

    /// <summary>
    /// Makes sure that a take after an apply starts a new branch.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Branch_StartsNewBranch()
    {
        string a = await _service.TakeAsync(VmId, "A", string.Empty);
        await _service.TakeAsync(VmId, "B", string.Empty);
        string c = await _service.BranchAsync(VmId, a, "C", string.Empty);

        SnapshotTree tree = SnapshotTree.Build(await _service.GetSnapshotsAsync(VmId));
        Assert.Equal(2, tree.Find(a)!.Children.Count(n => n.Kind == SnapshotNodeKind.Snapshot));
        Assert.Same(tree.Find(c), tree.CurrentState.Parent);
        Assert.Equal(1, tree.Find(c)!.Row);
    }

    /// <summary>
    /// Makes sure that a bad name stops a branch before the apply, so that the current state stays.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Branch_WithBadName_DoesNotApply()
    {
        string a = await _service.TakeAsync(VmId, "A", string.Empty);
        string b = await _service.TakeAsync(VmId, "B", string.Empty);

        await Assert.ThrowsAsync<HyperVServiceException>(() => _service.BranchAsync(VmId, a, "   ", string.Empty));

        Assert.Equal(b, (await _service.GetSnapshotsAsync(VmId)).CurrentSnapshotId);
    }

    /// <summary>
    /// Makes sure that a delete without the children option moves the children up, and moves the current state up
    /// when it came from the deleted checkpoint.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Delete_MergesIntoChildren()
    {
        string a = await _service.TakeAsync(VmId, "A", string.Empty);
        string b = await _service.TakeAsync(VmId, "B", string.Empty);
        string c = await _service.TakeAsync(VmId, "C", string.Empty);

        await _service.DeleteAsync(VmId, b, includeChildren: false);
        VmSnapshotList list = await _service.GetSnapshotsAsync(VmId);
        Assert.Equal(a, list.Snapshots.Single(s => s.Id == c).ParentId);

        await _service.DeleteAsync(VmId, c, includeChildren: false);
        Assert.Equal(a, (await _service.GetSnapshotsAsync(VmId)).CurrentSnapshotId);
    }

    /// <summary>
    /// Makes sure that a delete with the children option removes the subtree and moves the current state up.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task DeleteTree_RemovesSubtree()
    {
        string a = await _service.TakeAsync(VmId, "A", string.Empty);
        string b = await _service.TakeAsync(VmId, "B", string.Empty);
        await _service.TakeAsync(VmId, "C", string.Empty);
        string d = await _service.BranchAsync(VmId, a, "D", string.Empty);

        await _service.DeleteAsync(VmId, b, includeChildren: true);
        VmSnapshotList list = await _service.GetSnapshotsAsync(VmId);
        Assert.Equal(new[] { a, d }.Order(), list.Snapshots.Select(s => s.Id).Order());
        Assert.Equal(d, list.CurrentSnapshotId);

        await _service.ApplyAsync(VmId, d);
        await _service.DeleteAsync(VmId, a, includeChildren: true);
        list = await _service.GetSnapshotsAsync(VmId);
        Assert.Empty(list.Snapshots);
        Assert.Null(list.CurrentSnapshotId);
    }

    /// <summary>
    /// Makes sure that a rename changes the name and the description.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Update_ChangesNameAndNotes()
    {
        string a = await _service.TakeAsync(VmId, "A", string.Empty);
        await _service.UpdateAsync(VmId, a, " New ", "Notes");

        VmSnapshot s = (await _service.GetSnapshotsAsync(VmId)).Snapshots.Single();
        Assert.Equal(("New", "Notes"), (s.Name, s.Notes));
    }

    /// <summary>
    /// Makes sure that the service refuses bad arguments with a clear message.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task BadArguments_GiveServiceErrors()
    {
        await Assert.ThrowsAsync<HyperVServiceException>(() => _service.GetSnapshotsAsync("not-a-guid"));
        await Assert.ThrowsAsync<HyperVServiceException>(() => _service.TakeAsync(VmId, "", ""));
        await Assert.ThrowsAsync<HyperVServiceException>(() => _service.TakeAsync(VmId, new string('x', SnapshotServiceBase.MaxNameLength + 1), ""));
        await Assert.ThrowsAsync<HyperVServiceException>(() => _service.ApplyAsync(VmId, Guid.NewGuid().ToString()));
        await Assert.ThrowsAsync<HyperVServiceException>(() => _service.DeleteAsync(VmId, "x", false));
    }

    /// <summary>
    /// Makes sure that the thumbnail is null for bad arguments and has the size that the caller asks for.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Thumbnail_HasRequestedSize()
    {
        string a = await _service.TakeAsync(VmId, "A", string.Empty);

        var picture = await _service.GetThumbnailAsync(VmId, a, 64, 48);
        Assert.NotNull(picture);
        Assert.Equal(64 * 48 * 2, picture!.Rgb565.Length);
        Assert.Null(await _service.GetThumbnailAsync(VmId, Guid.NewGuid().ToString(), 64, 48));
        Assert.Null(await _service.GetThumbnailAsync(VmId, a, 0, 48));
    }

    /// <summary>
    /// Makes sure that the sample data makes valid trees.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task SeededTrees_AreValid()
    {
        var seeded = new DemoSnapshotService(TimeSpan.Zero);
        for (int i = 0; i < 6; i++)
        {
            string vm = Guid.NewGuid().ToString();
            SnapshotTree tree = SnapshotTree.Build(await seeded.GetSnapshotsAsync(vm));
            Assert.Equal(tree.SnapshotCount + 2, tree.Nodes.Count);
        }
    }
}
