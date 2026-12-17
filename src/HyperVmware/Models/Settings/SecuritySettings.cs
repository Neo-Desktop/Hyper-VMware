using HyperVmware.Models;

namespace HyperVmware.Models.Settings;

/// <summary>
/// The type of the key protector of a virtual machine. The key protector holds the keys of the virtual TPM
/// and of the encrypted state. Hyper-V needs one before it turns on the TPM or shielding.
/// </summary>
public enum KeyProtectorKind
{
    /// <summary>The virtual machine has no key protector (Hyper-V keeps a "null" key protector).</summary>
    None = 0,

    /// <summary>A local key protector. Its owner is a guardian on the host, for example "UntrustedGuardian".</summary>
    Local = 1,

    /// <summary>A key protector that also grants access to one or more other guardians, for example a Host Guardian Service.</summary>
    Guarded = 2,

    /// <summary>The host has a key protector, but it cannot tell its type (for example, the HGS client is not installed).</summary>
    Unknown = 3,
}

/// <summary>
/// The key protector of a virtual machine, as the settings service read it.
/// </summary>
/// <param name="Kind">The type of the key protector.</param>
/// <param name="OwnerName">The name of the owner guardian. Empty when not known.</param>
/// <param name="GuardianCount">The number of other guardians that can open the key.</param>
public sealed record KeyProtectorInfo(KeyProtectorKind Kind, string OwnerName, int GuardianCount)
{
    /// <summary>The value for a virtual machine without a key protector.</summary>
    public static KeyProtectorInfo None { get; } = new(KeyProtectorKind.None, string.Empty, 0);

    /// <summary>The name of the guardian that Hyper-V Manager and Set-VMKeyProtector -NewLocalKeyProtector use.</summary>
    public const string LocalGuardianName = "UntrustedGuardian";

    /// <summary>The value for a new local key protector that the dialog adds.</summary>
    public static KeyProtectorInfo NewLocal { get; } = new(KeyProtectorKind.Local, LocalGuardianName, 0);

    /// <summary>True when a key protector exists.</summary>
    public bool Exists => Kind != KeyProtectorKind.None;

    /// <summary>
    /// Gives a text that tells the type and the owner, for the settings dialog.
    /// </summary>
    /// <returns>The text.</returns>
    public string Describe() => Kind switch
    {
        KeyProtectorKind.Local => $"Local key protector (owner: {Owner})",
        KeyProtectorKind.Guarded => $"Guarded key protector (owner: {Owner}, {GuardianCount} other guardian{(GuardianCount == 1 ? string.Empty : "s")})",
        KeyProtectorKind.Unknown => "Key protector (the type is not known)",
        _ => "No key protector",
    };

    /// <summary>The owner name, or "unknown".</summary>
    private string Owner => OwnerName.Length > 0 ? OwnerName : "unknown";
}

/// <summary>
/// The Host Guardian Service (HGS) client state of the Hyper-V host.
/// </summary>
/// <param name="ClientAvailable">True when the host has the HGS client. The host needs it to make key protectors.</param>
/// <param name="IsHostGuarded">True when the host is a guarded host that passed attestation.</param>
/// <param name="AttestationServerUrl">The attestation server URL. Empty in local mode.</param>
public sealed record HostGuardianInfo(bool ClientAvailable, bool IsHostGuarded, string AttestationServerUrl)
{
    /// <summary>The value when the host has no HGS client or the read failed.</summary>
    public static HostGuardianInfo Unavailable { get; } = new(false, false, string.Empty);

    /// <summary>The value for a host that has the HGS client in local mode, for example Windows 11.</summary>
    public static HostGuardianInfo LocalMode { get; } = new(true, false, string.Empty);

    /// <summary>
    /// Gives a text that tells what the host can do, for the settings dialog.
    /// </summary>
    /// <returns>The text.</returns>
    public string Describe() =>
        !ClientAvailable
            ? "The Host Guardian Service client is not available on this host. The host cannot make key protectors."
            : IsHostGuarded
                ? $"This host is a guarded host. It gets keys from the Host Guardian Service{(AttestationServerUrl.Length > 0 ? $" at {AttestationServerUrl}" : string.Empty)}."
                : "This host is not a guarded host. It keeps the keys of local key protectors in its own guardian store.";
}

/// <summary>
/// The security settings of a virtual machine: key protector, virtual TPM, encryption and shielding.
/// VMware Workstation shows the same functions on its "Access Control" page.
/// </summary>
/// <param name="TpmEnabled">True when the virtual TPM is on. Generation 2 only.</param>
/// <param name="EncryptStateAndMigration">True when the saved state and the live migration traffic are encrypted.</param>
public sealed record SecuritySettings(bool TpmEnabled, bool EncryptStateAndMigration)
{
    /// <summary>
    /// True when the virtual machine is shielded. A shielded virtual machine has secure boot, a TPM and encrypted state.
    /// The host blocks the console, PowerShell Direct and the debugger.
    /// </summary>
    public bool Shielded { get; init; }

    /// <summary>The key protector that the service read. The dialog does not change it.</summary>
    public KeyProtectorInfo KeyProtector { get; init; } = KeyProtectorInfo.None;

    /// <summary>True to make a new local key protector before the other security changes.</summary>
    public bool CreateLocalKeyProtector { get; init; }

    /// <summary>The HGS client state of the host. The dialog does not change it.</summary>
    public HostGuardianInfo Host { get; init; } = HostGuardianInfo.Unavailable;

    /// <summary>True when the virtual machine has a key protector now, or gets one with this change.</summary>
    public bool HasKeyProtector => KeyProtector.Exists || CreateLocalKeyProtector;

    /// <summary>True when the host can make a new local key protector.</summary>
    public bool CanCreateKeyProtector => Host.ClientAvailable;

    /// <summary>The protection level.</summary>
    public VmProtection Protection => VmProtectionRules.From(TpmEnabled, EncryptStateAndMigration, Shielded);

    /// <summary>True when one of the values that Msvm_SecuritySettingData keeps is different from the other settings.</summary>
    /// <param name="other">The other settings.</param>
    /// <returns>True when TPM, encryption or shielding is different.</returns>
    public bool PolicyDiffers(SecuritySettings other) =>
        TpmEnabled != other.TpmEnabled || EncryptStateAndMigration != other.EncryptStateAndMigration || Shielded != other.Shielded;
}
