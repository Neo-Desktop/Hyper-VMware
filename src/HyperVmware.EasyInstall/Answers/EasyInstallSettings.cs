using HyperVmware.EasyInstall.GuestOs;

namespace HyperVmware.EasyInstall.Answers;

/// <summary>
/// The data that the user types on the "Easy Install Information" page of the wizard.
/// </summary>
public sealed record EasyInstallSettings
{
    /// <summary>The full name of the user, for example "Ada Lovelace".</summary>
    public string FullName { get; init; } = string.Empty;

    /// <summary>The account name of the user, for example "ada".</summary>
    public required string UserName { get; init; }

    /// <summary>The password of the user. For Windows Server, also the password of Administrator.</summary>
    public required string Password { get; init; }

    /// <summary>The computer name (Windows) or host name (Linux).</summary>
    public required string ComputerName { get; init; }

    /// <summary>The Windows product key. Empty to use the generic key of the edition, or no key.</summary>
    public string ProductKey { get; init; } = string.Empty;

    /// <summary>The Windows edition to install. Null for Linux.</summary>
    public WindowsEdition? Edition { get; init; }

    /// <summary>True to log on to Windows automatically one time after the installation.</summary>
    public bool AutoLogon { get; init; } = true;

    /// <summary>The language, keyboard and time zone of the guest.</summary>
    public GuestLocale Locale { get; init; } = GuestLocale.Default;
}
