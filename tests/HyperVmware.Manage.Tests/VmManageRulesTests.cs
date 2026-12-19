using HyperVmware.Manage;
using Xunit;
using HyperVmware.Models;

namespace HyperVmware.Manage.Tests;

/// <summary>
/// Tests the name rules and the state rule of <see cref="VmManageRules"/>.
/// </summary>
public class VmManageRulesTests
{
    /// <summary>
    /// Only an off or a suspended virtual machine can be deleted.
    /// </summary>
    /// <param name="state">The power state.</param>
    /// <param name="expected">True when Delete from Disk is available.</param>
    [Theory]
    [InlineData(VmState.Off, true)]
    [InlineData(VmState.Saved, true)]
    [InlineData(VmState.Running, false)]
    [InlineData(VmState.Paused, false)]
    [InlineData(VmState.Starting, false)]
    [InlineData(VmState.Saving, false)]
    [InlineData(VmState.Unknown, false)]
    public void CanDeleteOnlyWhenOffOrSuspended(VmState state, bool expected) =>
        Assert.Equal(expected, VmManageRules.CanDelete(state));

    /// <summary>
    /// Only an off or a saved virtual machine can get a new configuration version.
    /// </summary>
    /// <param name="state">The power state.</param>
    /// <param name="expected">True when Upgrade Configuration Version is available.</param>
    [Theory]
    [InlineData(VmState.Off, true)]
    [InlineData(VmState.Saved, true)]
    [InlineData(VmState.Running, false)]
    [InlineData(VmState.Paused, false)]
    public void CanUpgradeOnlyWhenOffOrSaved(VmState state, bool expected) =>
        Assert.Equal(expected, VmManageRules.CanUpgrade(state));

    /// <summary>
    /// The upgrade message tells the new version, or that the version was already the newest.
    /// </summary>
    [Fact]
    public void UpgradeMessage()
    {
        Assert.Contains("is now 12.0. It was 9.0.", VmManageRules.DescribeUpgrade("Web", "9.0", "12.0"));
        Assert.Contains("already has the newest", VmManageRules.DescribeUpgrade("Web", "12.0", "12.0"));
    }

    /// <summary>
    /// A correct name is accepted without the spaces at its ends.
    /// </summary>
    [Fact]
    public void ValidNameIsTrimmed()
    {
        Assert.Null(VmManageRules.ValidateName("  Web 01 (test)  ", out string clean));
        Assert.Equal("Web 01 (test)", clean);
    }

    /// <summary>
    /// An empty name, a name that is too long and a name with control characters are refused.
    /// </summary>
    /// <param name="name">The name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a\tb")]
    [InlineData("line\nbreak")]
    public void BadNameIsRefused(string? name) =>
        Assert.NotNull(VmManageRules.ValidateName(name, out _));

    /// <summary>
    /// The maximum length is accepted, and one character more is refused.
    /// </summary>
    [Fact]
    public void NameLengthLimit()
    {
        Assert.Null(VmManageRules.ValidateName(new string('x', VmManageRules.MaxNameLength), out _));
        Assert.NotNull(VmManageRules.ValidateName(new string('x', VmManageRules.MaxNameLength + 1), out _));
    }
}
