using HyperVmware.Manage;
using Xunit;

namespace HyperVmware.Manage.Tests;

/// <summary>
/// Tests the rules of template mode in <see cref="VmTemplateRules"/>.
/// </summary>
public class VmTemplateRulesTests
{
    /// <summary>
    /// Template mode blocks each guarded operation, and the reason names the virtual machine and the way to turn it off.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <param name="action">A part of the expected text.</param>
    [Theory]
    [InlineData(TemplateGuardedOperation.DeleteVm, "delete it")]
    [InlineData(TemplateGuardedOperation.DeleteSnapshot, "delete its snapshots")]
    [InlineData(TemplateGuardedOperation.Migrate, "move it")]
    [InlineData(TemplateGuardedOperation.EditDisks, "edit its disks")]
    public void TemplateBlocksGuardedOperations(TemplateGuardedOperation operation, string action)
    {
        string? reason = VmTemplateRules.BlockReason(true, operation, "Base Win11");

        Assert.NotNull(reason);
        Assert.Contains("\"Base Win11\" is a template", reason);
        Assert.Contains(action, reason);
        Assert.Contains("Template Mode", reason);
    }

    /// <summary>
    /// A virtual machine that is not a template has no blocked operations.
    /// </summary>
    [Fact]
    public void NormalVmIsNotBlocked()
    {
        foreach (TemplateGuardedOperation operation in Enum.GetValues<TemplateGuardedOperation>())
        {
            Assert.Null(VmTemplateRules.BlockReason(false, operation, "Web"));
        }
    }

    /// <summary>
    /// The confirmation text tells what template mode blocks when it goes on, and what can break when it goes off.
    /// </summary>
    [Fact]
    public void ConfirmTextTellsTheEffect()
    {
        Assert.Contains("migrate it", VmTemplateRules.ConfirmText(true, "Base"));
        Assert.Contains("Linked clones", VmTemplateRules.ConfirmText(false, "Base"));
    }
}
