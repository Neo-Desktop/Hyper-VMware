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
    /// True when Windows Setup checks for a TPM, Secure Boot and 4 GB of memory (Windows 11). The wizard then selects a virtual TPM,
    /// and Easy Install skips only the checks of the parts that the virtual machine does not have.
    /// </summary>
    public bool NeedsWindows11Hardware { get; init; }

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

    /// <summary>
    /// True when the guest needs the processor compatibility for older operating systems
    /// (Hyper-V LimitCPUID, PowerShell -CompatibilityForOlderOperatingSystemsEnabled).
    /// Windows NT 4.0, Windows 9x and MS-DOS stop with an error during Setup on a new processor without it.
    /// </summary>
    public bool NeedsProcessorCompatibility { get; init; }

    /// <summary>
    /// True when the guest has no driver for the synthetic network adapter.
    /// The wizard then adds a legacy (emulated DEC 21140) network adapter. Generation 1 only.
    /// </summary>
    public bool NeedsLegacyNetworkAdapter { get; init; }

    /// <summary>True for an operating system that is older than Windows Vista and starts only from BIOS firmware.</summary>
    public bool IsLegacy => NeedsProcessorCompatibility || NeedsLegacyNetworkAdapter;

    /// <summary>The editions to show when the installer disc does not list its own editions. Empty for Linux.</summary>
    public IReadOnlyList<WindowsEdition> Editions { get; init; } = Array.Empty<WindowsEdition>();

    /// <inheritdoc />
    public override string ToString() => DisplayName;
}
