using HyperVmware.Models;

namespace HyperVmware.Manage;

/// <summary>
/// The rules for the Rename and Delete from Disk commands of a virtual machine.
/// The class does not use Hyper-V, so that the tests can run on all platforms.
/// </summary>
public static class VmManageRules
{
    /// <summary>The maximum length of a virtual machine name. Hyper-V does not accept a longer name.</summary>
    public const int MaxNameLength = 100;

    /// <summary>
    /// Gives true when the virtual machine can be deleted in the state. As in VMware Workstation,
    /// the virtual machine must be off or suspended. A suspended virtual machine loses its saved state.
    /// </summary>
    /// <param name="state">The power state of the virtual machine.</param>
    /// <returns>True when the state is off or saved.</returns>
    public static bool CanDelete(VmState state) => state is VmState.Off or VmState.Saved;

    /// <summary>
    /// Checks a new name for a virtual machine and removes the spaces at the start and at the end.
    /// </summary>
    /// <param name="name">The name that the user typed.</param>
    /// <param name="clean">The name without the spaces at the start and at the end. Empty when the name is null.</param>
    /// <returns>Null when the name is correct, or else the error text for the user.</returns>
    public static string? ValidateName(string? name, out string clean)
    {
        clean = name?.Trim() ?? string.Empty;
        if (clean.Length == 0)
        {
            return "Type a name for the virtual machine.";
        }

        if (clean.Length > MaxNameLength)
        {
            return $"The name must have {MaxNameLength} characters or less.";
        }

        foreach (char c in clean)
        {
            if (char.IsControl(c))
            {
                return "The name must not have control characters, for example a tab or a line break.";
            }
        }

        return null;
    }
}
