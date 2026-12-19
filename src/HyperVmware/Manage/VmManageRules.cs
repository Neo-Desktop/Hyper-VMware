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
    /// Gives true when the configuration version of the virtual machine can be upgraded in the state.
    /// Hyper-V needs the virtual machine to be off or saved.
    /// </summary>
    /// <param name="state">The power state of the virtual machine.</param>
    /// <returns>True when the state is off or saved.</returns>
    public static bool CanUpgrade(VmState state) => state is VmState.Off or VmState.Saved;

    /// <summary>
    /// Gives the message for the user after an upgrade of the configuration version.
    /// </summary>
    /// <param name="name">The name of the virtual machine.</param>
    /// <param name="before">The version before the upgrade, for example "9.0".</param>
    /// <param name="after">The version after the upgrade.</param>
    /// <returns>The message.</returns>
    public static string DescribeUpgrade(string name, string before, string after) =>
        string.Equals(before, after, StringComparison.OrdinalIgnoreCase)
            ? $"\"{name}\" already has the newest configuration version that this host supports ({after})."
            : $"The configuration version of \"{name}\" is now {after}. It was {before}.";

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
