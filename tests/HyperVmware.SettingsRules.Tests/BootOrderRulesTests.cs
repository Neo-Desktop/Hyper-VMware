using HyperVmware.SettingsRules;
using Xunit;

namespace HyperVmware.SettingsRules.Tests;

/// <summary>
/// Tests for <see cref="BootOrderRules"/>.
/// </summary>
public class BootOrderRulesTests
{
    private static readonly Dictionary<string, IReadOnlyList<string>> None = new();

    /// <summary>
    /// Checks that the order of the user stays when no drive moved.
    /// </summary>
    [Fact]
    public void KeepsTheWantedOrder() =>
        Assert.Equal(new[] { "net", "disk", "dvd" }, BootOrderRules.Rebuild(new[] { "net", "disk", "dvd" }, None, new[] { "disk", "dvd", "net" }));

    /// <summary>
    /// Checks that the new entry of a moved drive goes to the position of the old entry. A drive can have more than one old entry.
    /// </summary>
    [Fact]
    public void MovedDriveKeepsItsPosition()
    {
        var replaced = new Dictionary<string, IReadOnlyList<string>> { ["file"] = new[] { "disk2" }, ["disk"] = new[] { "disk2" } };
        Assert.Equal(
            new[] { "disk2", "dvd", "net" },
            BootOrderRules.Rebuild(new[] { "file", "disk", "dvd", "net" }, replaced, new[] { "dvd", "net", "disk2" }));
    }

    /// <summary>
    /// Checks that the entry of a removed drive goes away, and that an entry that only the host has goes last.
    /// </summary>
    [Fact]
    public void FollowsTheHost() =>
        Assert.Equal(new[] { "net", "new" }, BootOrderRules.Rebuild(new[] { "gone", "NET" }, None, new[] { "new", "net" }).Select(e => e.ToLowerInvariant()));
}
