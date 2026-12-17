namespace HyperVmware.EasyInstall.GuestOs;

/// <summary>
/// A guest operating system that the New Virtual Machine wizard knows, with its recommended hardware.
/// </summary>
public sealed record GuestOsProfile
{
    /// <summary>The fixed identifier, for example "windows11".</summary>
    public required string Id { get; init; }

    /// <summary>The display name, for example "Windows 11".</summary>
    public required string DisplayName { get; init; }

    /// <summary>The group of the operating system.</summary>
    public required GuestOsFamily Family { get; init; }

    /// <summary>True for Windows Server. Server editions install with an Administrator password.</summary>
    public bool IsServer { get; init; }

    /// <summary>True when Easy Install can install this operating system without user input.</summary>
    public bool SupportsEasyInstall { get; init; }

    /// <summary>
    /// True when Windows Setup must skip its TPM, Secure Boot and memory checks.
    /// Windows 11 needs this, because the wizard does not add a virtual TPM.
    /// </summary>
    public bool NeedsHardwareCheckBypass { get; init; }

    /// <summary>The recommended startup memory in megabytes.</summary>
    public int MemoryMB { get; init; } = 2048;

    /// <summary>The recommended number of virtual processors.</summary>
    public int Processors { get; init; } = 2;

    /// <summary>The recommended size of the virtual hard disk in gigabytes.</summary>
    public int DiskGB { get; init; } = 32;

    /// <summary>The recommended virtual machine generation (1 or 2).</summary>
    public int Generation { get; init; } = 2;

    /// <summary>The recommended Secure Boot template for generation 2.</summary>
    public SecureBootTemplate SecureBoot { get; init; } = SecureBootTemplate.MicrosoftUefiCertificateAuthority;

    /// <summary>The editions to show when the installer disc does not list its own editions. Empty for Linux.</summary>
    public IReadOnlyList<WindowsEdition> Editions { get; init; } = Array.Empty<WindowsEdition>();

    /// <inheritdoc />
    public override string ToString() => DisplayName;
}
