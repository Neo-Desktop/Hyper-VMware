namespace HyperVmware.Manage;

/// <summary>
/// An operation that template mode can block, because it changes or removes the disks that linked clones use.
/// </summary>
public enum TemplateGuardedOperation
{
    /// <summary>Delete from Disk: removes the virtual machine and deletes its disks.</summary>
    DeleteVm,

    /// <summary>Delete a snapshot. Hyper-V merges the snapshot disk into its child disk, which changes the parent of a clone.</summary>
    DeleteSnapshot,

    /// <summary>Migrate: moves the virtual machine or its storage to a different host or folder.</summary>
    Migrate,

    /// <summary>Virtual Disk Utilities: compact, convert, expand or merge the disks.</summary>
    EditDisks,
}

/// <summary>
/// The rules of template mode, as in VMware Workstation (Settings > Options > Advanced > Enable Template mode).
/// A template is the parent of linked clones. The disks of a linked clone use the snapshot disks of the template as parents,
/// so these disks must not change. The class does not use Hyper-V, so that the tests can run on all platforms.
/// </summary>
public static class VmTemplateRules
{
    /// <summary>
    /// Gives the reason why an operation is blocked.
    /// </summary>
    /// <param name="isTemplate">True when template mode is on for the virtual machine.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="vmName">The name of the virtual machine, for the text.</param>
    /// <returns>Null when the operation can run, or else the text for the user.</returns>
    public static string? BlockReason(bool isTemplate, TemplateGuardedOperation operation, string vmName)
    {
        if (!isTemplate)
        {
            return null;
        }

        string action = operation switch
        {
            TemplateGuardedOperation.DeleteVm => "delete it",
            TemplateGuardedOperation.DeleteSnapshot => "delete its snapshots",
            TemplateGuardedOperation.Migrate => "move it",
            _ => "edit its disks",
        };

        return $"\"{vmName}\" is a template. Linked clones can use its disks, so you cannot {action}. "
            + "To turn off template mode, click VM > Manage > Template Mode.";
    }

    /// <summary>
    /// Gives the question that the application asks before it turns template mode on or off.
    /// </summary>
    /// <param name="turnOn">True to turn template mode on.</param>
    /// <param name="vmName">The name of the virtual machine.</param>
    /// <returns>The question.</returns>
    public static string ConfirmText(bool turnOn, string vmName) => turnOn
        ? $"Turn on template mode for \"{vmName}\"?\n\n"
            + "A template is the parent of linked clones. Hyper-VMware then does not let you delete the virtual machine, delete its snapshots, "
            + "migrate it or edit its disks, because these operations break the linked clones.\n\n"
            + "You can still start the template, change its settings and take more snapshots. "
            + "Template mode is stored in the library of this computer. Other applications, for example Hyper-V Manager, do not know it."
        : $"Turn off template mode for \"{vmName}\"?\n\n"
            + "Linked clones of this virtual machine stop working when you delete the snapshots that they use, or move or delete its disks.";
}
