namespace HyperVmware.Manage;

/// <summary>
/// The result of Delete from Disk: the virtual hard disk files that were deleted, kept or not deleted.
/// </summary>
/// <param name="DeletedFiles">The files that were deleted, or that were already not there after the virtual machine was removed.</param>
/// <param name="KeptFiles">The files that another virtual machine uses, for example the parent disk of a linked clone. They were not deleted.</param>
/// <param name="FailedFiles">The files that could not be deleted. The user must delete them.</param>
public sealed record VmDeleteResult(
    IReadOnlyList<string> DeletedFiles,
    IReadOnlyList<string> KeptFiles,
    IReadOnlyList<string> FailedFiles)
{
    /// <summary>A result with no files, for a virtual machine that has no virtual hard disk.</summary>
    public static VmDeleteResult Empty { get; } = new(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());

    /// <summary>
    /// Makes the text that tells the user about the kept and the failed files.
    /// </summary>
    /// <param name="vmName">The name of the deleted virtual machine.</param>
    /// <returns>The text, or null when all the files were deleted.</returns>
    public string? Describe(string vmName)
    {
        if (KeptFiles.Count == 0 && FailedFiles.Count == 0)
        {
            return null;
        }

        var text = new System.Text.StringBuilder($"\"{vmName}\" was deleted.");
        if (KeptFiles.Count > 0)
        {
            text.Append("\n\nThese disks were kept, because another virtual machine uses them:\n")
                .AppendJoin('\n', KeptFiles);
        }

        if (FailedFiles.Count > 0)
        {
            text.Append("\n\nThese disks could not be deleted. Delete them on the host:\n")
                .AppendJoin('\n', FailedFiles);
        }

        return text.ToString();
    }
}
