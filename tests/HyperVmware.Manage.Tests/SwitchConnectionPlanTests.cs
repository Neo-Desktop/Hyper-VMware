using HyperVmware.Manage;
using Xunit;

namespace HyperVmware.Manage.Tests;

/// <summary>
/// Tests for the switch selection of an import (<see cref="SwitchConnectionPlan"/>).
/// </summary>
public sealed class SwitchConnectionPlanTests
{
    private static readonly HostSwitch External = new("11111111-0000-0000-0000-000000000000", "External");
    private static readonly HostSwitch Lab = new("22222222-0000-0000-0000-000000000000", "Lab");
    private static readonly HostSwitch[] Host = { External, Lab };

    /// <summary>A connection to a switch that the host has does not change.</summary>
    [Fact]
    public void KnownSwitchStays()
    {
        SwitchConnectionPlan plan = SwitchConnectionPlan.Create(new[] { new AdapterConnection("a", External.Id, "Old name") }, Host);
        Assert.Empty(plan.Changes);
        Assert.Empty(plan.Missing);
    }

    /// <summary>A switch with the same name replaces a switch with a different GUID.</summary>
    [Fact]
    public void SameNameConnects()
    {
        SwitchConnectionPlan plan = SwitchConnectionPlan.Create(new[] { new AdapterConnection("a", "other", "lab") }, Host);
        Assert.Equal(new[] { new SwitchConnectionChange("a", Lab) }, plan.Changes);
        Assert.Empty(plan.Missing);
    }

    /// <summary>A missing switch is in the list one time, also when the name is not known.</summary>
    [Fact]
    public void MissingSwitchesAreListedOnce()
    {
        SwitchConnectionPlan plan = SwitchConnectionPlan.Create(
            new[] { new AdapterConnection("a", "x", "Prod"), new AdapterConnection("snapshot-a", "X", "Prod"), new AdapterConnection("b", "y", "") }, Host);
        Assert.Equal(new[] { new MissingSwitch("x", "Prod"), new MissingSwitch("y", "") }, plan.Missing);
    }

    /// <summary>The selection of the user connects or disconnects all the adapters of the missing switch.</summary>
    [Fact]
    public void SelectionIsUsed()
    {
        var connections = new[] { new AdapterConnection("a", "x", "Prod"), new AdapterConnection("snapshot-a", "x", "Prod"), new AdapterConnection("b", "y", "Lab") };
        SwitchConnectionPlan plan = SwitchConnectionPlan.Create(
            connections, Host, new Dictionary<string, string> { ["X"] = "External", ["y"] = string.Empty });

        Assert.Equal(
            new[] { new SwitchConnectionChange("a", External), new SwitchConnectionChange("snapshot-a", External), new SwitchConnectionChange("b", null) },
            plan.Changes);
        Assert.Empty(plan.Missing);
    }

    /// <summary>A selected switch that is not on the host any more is missing again.</summary>
    [Fact]
    public void SelectedSwitchCanBeMissing()
    {
        SwitchConnectionPlan plan = SwitchConnectionPlan.Create(
            new[] { new AdapterConnection("a", "x", "Prod") }, Host, new Dictionary<string, string> { ["x"] = "Deleted" });
        Assert.Single(plan.Missing);
        Assert.Empty(plan.Changes);
    }
}
