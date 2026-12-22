using HyperVmware.EasyInstall.GuestOs;

namespace HyperVmware.EasyInstall.Answers;

/// <summary>
/// All the data that an answer file generator needs.
/// </summary>
/// <param name="Profile">The guest operating system.</param>
/// <param name="Settings">The data from the "Easy Install Information" page.</param>
/// <param name="Generation">The virtual machine generation: 1 (BIOS) or 2 (UEFI).</param>
public sealed record AnswerContext(GuestOsProfile Profile, EasyInstallSettings Settings, int Generation)
{
    /// <summary>
    /// The salt for the Linux password hash. Null for a random salt. Tests give a fixed salt
    /// so that the output is always the same.
    /// </summary>
    public string? PasswordSalt { get; init; }

    /// <summary>True when the virtual machine has a virtual TPM.</summary>
    public bool HasTpm { get; init; }

    /// <summary>True when the virtual machine starts with Secure Boot.</summary>
    public bool HasSecureBoot { get; init; }

    /// <summary>The startup memory in megabytes. Zero when it is not known.</summary>
    public long MemoryMB { get; init; }

    /// <summary>True for a UEFI (generation 2) virtual machine.</summary>
    public bool IsUefi => Generation == 2;
}
