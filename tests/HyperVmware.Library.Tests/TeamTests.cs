using HyperVmware.Library;
using HyperVmware.Models;
using Xunit;

namespace HyperVmware.Library.Tests;

/// <summary>
/// Tests of the teams: the team settings of folders, the start order of the members,
/// the group power plan and run, and the transfer of library data to a different host.
/// </summary>
public sealed class TeamTests
{
    private static readonly TestVm Dc = new("11111111-0000-0000-0000-000000000001", "DC");
    private static readonly TestVm Sql = new("11111111-0000-0000-0000-000000000002", "SQL");
    private static readonly TestVm Web = new("11111111-0000-0000-0000-000000000003", "Web");
    private static readonly TestVm App = new("11111111-0000-0000-0000-000000000004", "App");
    private static readonly TestVm Other = new("11111111-0000-0000-0000-000000000005", "Other");
    private static readonly TestVm[] All = { Dc, Sql, Web, App, Other };

    /// <summary>
    /// The members of a team are the virtual machines in the folder and in its subfolders. The start order comes first,
    /// and the other members follow in name order. Unknown GUIDs in the start order are ignored.
    /// </summary>
    [Fact]
    public void GetGroupMembers_UsesStartOrderThenNames()
    {
        var library = new VmLibrary();
        string lab = library.CreateFolder("Lab", null).Id;
        string web = library.CreateFolder("Web", lab).Id;
        library.MoveVm(Dc.Id, lab);
        library.MoveVm(Sql.Id, lab);
        library.MoveVm(Web.Id, web);
        library.MoveVm(App.Id, web);

        Assert.Equal(new[] { App, Dc, Sql, Web }, library.GetGroupMembers(lab, All));

        library.SetTeam(lab, new LibraryTeam { StartOrder = { "unknown", Dc.Id.ToLowerInvariant(), Sql.Id } });
        Assert.Equal(new[] { Dc, Sql, App, Web }, library.GetGroupMembers(lab, All));
        Assert.Equal(new[] { App, Web }, library.GetGroupMembers(web, All));
        Assert.Equal(All.Length, library.GetGroupMembers(null, All).Count);
        Assert.Empty(library.GetGroupMembers("missing", All));
    }

    /// <summary>
    /// A tag group has the virtual machines with the tag, in name order. Case is ignored.
    /// </summary>
    [Fact]
    public void GetTagMembers_UsesNameOrder()
    {
        var library = new VmLibrary();
        library.SetTags(Web.Id, new[] { "prod" });
        library.SetTags(Dc.Id, new[] { "Prod", "windows" });

        Assert.Equal(new[] { Dc, Web }, library.GetTagMembers("PROD", All));
    }

    /// <summary>
    /// The library keeps a clean copy of the team settings, sends one change event for each real change,
    /// and keeps the settings in the stored data.
    /// </summary>
    [Fact]
    public void SetTeam_NormalizesAndRoundTrips()
    {
        var library = new VmLibrary();
        string lab = library.CreateFolder("Lab", null).Id;
        int changes = 0;
        library.Changed += (_, _) => changes++;

        library.SetTeam(lab, new LibraryTeam { StartDelaySeconds = 9999, StartOrder = { Dc.Id, " ", Dc.Id.ToLowerInvariant(), Web.Id } });
        library.SetTeam(lab, new LibraryTeam { StartDelaySeconds = LibraryTeam.MaxStartDelaySeconds, StartOrder = { Dc.Id, Web.Id } });

        Assert.Equal(1, changes);
        LibraryTeam team = Assert.IsType<LibraryTeam>(library.GetTeam(lab));
        Assert.Equal(LibraryTeam.MaxStartDelaySeconds, team.StartDelaySeconds);
        Assert.Equal(new[] { Dc.Id, Web.Id }, team.StartOrder);

        // A change of the copy does not change the library.
        team.StartOrder.Clear();
        Assert.Equal(2, library.GetTeam(lab)!.StartOrder.Count);

        LibraryData? data = JsonLibraryStore.Deserialize(JsonLibraryStore.Serialize(library.ToData()));
        var copy = new VmLibrary(data);
        Assert.True(copy.IsTeam(lab));
        Assert.Equal(new[] { Dc.Id, Web.Id }, copy.GetTeam(lab)!.StartOrder);

        library.SetTeam(lab, null);
        Assert.False(library.IsTeam(lab));
        Assert.Throws<LibraryException>(() => library.SetTeam("missing", new LibraryTeam()));
    }

    /// <summary>
    /// Stored data without team settings (version 1 files) gives folders that are not teams.
    /// </summary>
    [Fact]
    public void OldData_HasNoTeams()
    {
        LibraryData? data = JsonLibraryStore.Deserialize("""{"Version":1,"Folders":[{"Id":"a","Name":"Lab"}],"VirtualMachines":{}}""");
        var library = new VmLibrary(data);

        Assert.False(library.IsTeam("a"));
        Assert.Null(library.GetTeam("a"));
    }

    /// <summary>
    /// The team of a virtual machine is the nearest team folder above it.
    /// </summary>
    [Fact]
    public void FindTeamOf_FindsNearestTeam()
    {
        var library = new VmLibrary();
        string lab = library.CreateFolder("Lab", null).Id;
        string web = library.CreateFolder("Web", lab).Id;
        library.MoveVm(Web.Id, web);
        library.MoveVm(Other.Id, null);

        Assert.Null(library.FindTeamOf(Web.Id));
        library.SetTeam(lab, new LibraryTeam());
        Assert.Equal(lab, library.FindTeamOf(Web.Id)?.Id);
        library.SetTeam(web, new LibraryTeam());
        Assert.Equal(web, library.FindTeamOf(Web.Id)?.Id);
        Assert.Null(library.FindTeamOf(Other.Id));
    }

    /// <summary>
    /// Power On goes in start order, skips the members that run already, and waits only between two members that start.
    /// </summary>
    [Fact]
    public void Plan_PowerOnUsesStartOrderAndDelay()
    {
        var states = new Dictionary<TestVm, VmState> { [Dc] = VmState.Running, [Sql] = VmState.Off, [Web] = VmState.Saved };
        IReadOnlyList<TeamPowerStep<TestVm>> plan = TeamPower.Plan(new[] { Dc, Sql, Web }, vm => states[vm], VmPowerAction.PowerOn, TimeSpan.FromSeconds(10));

        Assert.Equal(new[] { Dc, Sql, Web }, plan.Select(s => s.Member));
        Assert.Equal(new[] { false, true, true }, plan.Select(s => s.Run));
        Assert.Equal(new[] { TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromSeconds(10) }, plan.Select(s => s.DelayBefore));
    }

    /// <summary>
    /// Shut Down, Suspend and Power Off go in the opposite order, without a delay.
    /// </summary>
    [Theory]
    [InlineData(VmPowerAction.ShutDown)]
    [InlineData(VmPowerAction.Suspend)]
    [InlineData(VmPowerAction.PowerOff)]
    public void Plan_StopUsesOppositeOrderWithoutDelay(VmPowerAction action)
    {
        IReadOnlyList<TeamPowerStep<TestVm>> plan = TeamPower.Plan(new[] { Dc, Sql, Web }, _ => VmState.Running, action, TimeSpan.FromSeconds(10));

        Assert.Equal(new[] { Web, Sql, Dc }, plan.Select(s => s.Member));
        Assert.All(plan, s => Assert.True(s.Run));
        Assert.All(plan, s => Assert.Equal(TimeSpan.Zero, s.DelayBefore));
    }

    /// <summary>
    /// The run keeps the order, waits the planned delays, continues after an error and gives all errors in the result.
    /// </summary>
    [Fact]
    public async Task RunAsync_ContinuesAfterErrorAndReports()
    {
        var states = new Dictionary<TestVm, VmState> { [Dc] = VmState.Off, [Sql] = VmState.Off, [Web] = VmState.Running, [App] = VmState.Off };
        IReadOnlyList<TeamPowerStep<TestVm>> plan = TeamPower.Plan(new[] { Dc, Sql, Web, App }, vm => states[vm], VmPowerAction.PowerOn, TimeSpan.FromSeconds(3));
        var calls = new List<string>();
        var progress = new List<TeamPowerProgress>();

        TeamPowerResult<TestVm> result = await TeamPower.RunAsync(
            plan,
            VmPowerAction.PowerOn,
            vm => vm.Name,
            (vm, _) =>
            {
                calls.Add(vm.Name);
                return vm == Sql ? Task.FromException(new InvalidOperationException("No memory.")) : Task.CompletedTask;
            },
            (delay, _) =>
            {
                calls.Add($"wait {delay.TotalSeconds}");
                return Task.CompletedTask;
            },
            new SynchronousProgress<TeamPowerProgress>(progress.Add),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new[] { "DC", "wait 3", "SQL", "wait 3", "App" }, calls);
        Assert.Equal(new[] { Dc, App }, result.Completed);
        Assert.Equal(new[] { Web }, result.Skipped);
        Assert.False(result.Succeeded);
        Assert.Equal((Sql, "No memory."), Assert.Single(result.Failed));
        Assert.Contains(progress, p => p.Text == "Powering on SQL (2 of 4)");
        Assert.Contains(progress, p => p.Text == "Waiting 3 s before App");
        Assert.Equal(4, progress[^1].Done);
    }

    /// <summary>
    /// A stop request ends the run before the next member.
    /// </summary>
    [Fact]
    public async Task RunAsync_StopsOnCancel()
    {
        using var cancellation = new CancellationTokenSource();
        IReadOnlyList<TeamPowerStep<TestVm>> plan = TeamPower.Plan(new[] { Dc, Sql }, _ => VmState.Off, VmPowerAction.PowerOn, TimeSpan.Zero);
        var calls = new List<string>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TeamPower.RunAsync(
            plan,
            VmPowerAction.PowerOn,
            vm => vm.Name,
            (vm, _) =>
            {
                calls.Add(vm.Name);
                cancellation.Cancel();
                return Task.CompletedTask;
            },
            cancellationToken: cancellation.Token));

        Assert.Equal(new[] { "DC" }, calls);
    }

    /// <summary>
    /// The delay text is short and easy to read.
    /// </summary>
    [Theory]
    [InlineData(0, "0 s")]
    [InlineData(45, "45 s")]
    [InlineData(120, "2 min")]
    [InlineData(125, "2 min 5 s")]
    public void FormatDelay_GivesShortText(int seconds, string expected)
    {
        Assert.Equal(expected, TeamPower.FormatDelay(TimeSpan.FromSeconds(seconds)));
    }

    /// <summary>
    /// After a migration, the new host gets the tags, the template mode and the folder with the same path, and the old host forgets
    /// the virtual machine, also in the start order of its teams.
    /// </summary>
    [Fact]
    public void TransferEntry_MovesTagsAndFolder()
    {
        var source = new VmLibrary();
        string lab = source.CreateFolder("Lab", null).Id;
        string web = source.CreateFolder("Web", lab).Id;
        source.MoveVm(Web.Id, web);
        source.SetTags(Web.Id, new[] { "prod", "iis" });
        source.SetTemplate(Web.Id, true);
        source.SetTeam(lab, new LibraryTeam { StartOrder = { Dc.Id, Web.Id } });

        var target = new VmLibrary();
        string targetLab = target.CreateFolder("lab", null).Id;
        string targetWeb = target.CreateFolder("web", targetLab).Id;

        VmLibrary.TransferEntry(source, target, Web.Id);

        Assert.Equal(targetWeb, target.GetFolderId(Web.Id));
        Assert.Equal(new[] { "iis", "prod" }, target.GetTags(Web.Id));
        Assert.True(target.IsTemplate(Web.Id));
        Assert.False(source.IsTemplate(Web.Id));
        Assert.Null(source.GetFolderId(Web.Id));
        Assert.Empty(source.GetTags(Web.Id));
        Assert.Equal(new[] { Dc.Id }, source.GetTeam(lab)!.StartOrder);

        // A target without the folder path puts the virtual machine at the top level.
        var empty = new VmLibrary();
        VmLibrary.TransferEntry(target, empty, Web.Id);
        Assert.Null(empty.GetFolderId(Web.Id));
        Assert.Equal(new[] { "iis", "prod" }, empty.GetTags(Web.Id));
    }

    /// <summary>
    /// A progress that calls its action at once, so that the test sees all values in order.
    /// </summary>
    /// <typeparam name="T">The progress value type.</typeparam>
    /// <param name="action">The action.</param>
    private sealed class SynchronousProgress<T>(Action<T> action) : IProgress<T>
    {
        /// <inheritdoc />
        public void Report(T value) => action(value);
    }
}
