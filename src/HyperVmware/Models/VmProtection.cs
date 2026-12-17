namespace HyperVmware.Models;

/// <summary>
/// The protection level of a virtual machine. VMware Workstation shows the same levels as
/// "Not encrypted", "Encrypted" and "Encrypted with restrictions".
/// </summary>
public enum VmProtection
{
    /// <summary>No virtual TPM, no state encryption and no shielding.</summary>
    None = 0,

    /// <summary>The virtual TPM or the encryption of the saved state and the migration traffic is on.</summary>
    Encrypted = 1,

    /// <summary>The virtual machine is shielded: it is encrypted and the host administrator cannot see into it.</summary>
    Shielded = 2,
}

/// <summary>
/// Calculates and names the <see cref="VmProtection"/> level. The VM list and the settings dialog use the same rules.
/// </summary>
public static class VmProtectionRules
{
    /// <summary>
    /// Calculates the protection level from the security values of Hyper-V.
    /// </summary>
    /// <param name="tpmEnabled">True when the virtual TPM is on.</param>
    /// <param name="encryptState">True when the saved state and the migration traffic are encrypted.</param>
    /// <param name="shielded">True when shielding is requested.</param>
    /// <returns>The protection level. Shielding has priority.</returns>
    public static VmProtection From(bool tpmEnabled, bool encryptState, bool shielded) =>
        shielded ? VmProtection.Shielded
        : tpmEnabled || encryptState ? VmProtection.Encrypted
        : VmProtection.None;

    /// <summary>
    /// Gives the text for a protection level, for the VM list and the dialog summary.
    /// </summary>
    /// <param name="protection">The protection level.</param>
    /// <returns>The text, for example "Encrypted".</returns>
    public static string Text(VmProtection protection) => protection switch
    {
        VmProtection.Encrypted => "Encrypted",
        VmProtection.Shielded => "Encrypted, restricted (shielded)",
        _ => "Not encrypted",
    };
}
