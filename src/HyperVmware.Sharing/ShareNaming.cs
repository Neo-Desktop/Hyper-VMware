namespace HyperVmware.Sharing;

/// <summary>
/// The names of the host objects for the shared folders of one virtual machine: the local account and the SMB shares.
/// </summary>
/// <remarks>
/// Each virtual machine gets its own local account on the host. Only that account has access to the
/// SMB shares of the virtual machine. Thus, a guest cannot open the shared folders of a different virtual machine.
/// </remarks>
public static class ShareNaming
{
    /// <summary>The start of each account name. Windows local account names have 20 characters or fewer.</summary>
    public const string AccountPrefix = "hvm_";

    /// <summary>The start of each SMB share name.</summary>
    public const string SharePrefix = "HVM-";

    /// <summary>The description of the local accounts and the shares.</summary>
    public const string Description = "Hyper-VMware shared folders";

    /// <summary>
    /// Gives the local account name for a virtual machine: "hvm_" and the first 16 hexadecimal digits of its GUID.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The account name, 20 characters.</returns>
    public static string AccountName(Guid vmId) => AccountPrefix + vmId.ToString("N")[..16];

    /// <summary>
    /// Gives the prefix of all SMB share names of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The prefix, for example "HVM-0123abcd-".</returns>
    public static string SharePrefixFor(Guid vmId) => SharePrefix + vmId.ToString("N")[..8] + "-";

    /// <summary>
    /// Gives the SMB share name of one shared folder. The name ends with '$', so the host does not show the share in a network list.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="folderName">A valid shared folder name.</param>
    /// <returns>The share name, for example "HVM-0123abcd-Projects$". Spaces change to '_'.</returns>
    public static string ShareName(Guid vmId, string folderName) =>
        SharePrefixFor(vmId) + folderName.Replace(' ', '_') + "$";
}
