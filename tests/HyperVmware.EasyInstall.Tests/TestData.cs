using HyperVmware.EasyInstall.Answers;
using HyperVmware.EasyInstall.GuestOs;

namespace HyperVmware.EasyInstall.Tests;

/// <summary>
/// Shared test data: a fixed locale, fixed settings and a fixed salt, so that the outputs are always the same.
/// </summary>
internal static class TestData
{
    /// <summary>The fixed salt for the password hashes.</summary>
    public const string Salt = "abcdefgh";

    /// <summary>A fixed locale for the United Kingdom.</summary>
    public static GuestLocale Locale { get; } = new("en-GB", "0809:00000809", "GMT Standard Time", "en_GB.UTF-8", "gb", "Europe/London");

    /// <summary>
    /// Makes Easy Install settings.
    /// </summary>
    /// <param name="user">The user name.</param>
    /// <param name="computer">The computer name.</param>
    /// <returns>The settings.</returns>
    public static EasyInstallSettings Settings(string user = "ada", string computer = "TESTVM") => new()
    {
        FullName = "Ada \"Countess\" Lovelace",
        UserName = user,
        Password = "S3cret!pass",
        ComputerName = computer,
        Locale = Locale,
    };

    /// <summary>
    /// Makes an answer context with the fixed salt.
    /// </summary>
    /// <param name="profile">The guest profile.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="generation">The generation.</param>
    /// <returns>The context.</returns>
    public static AnswerContext Context(GuestOsProfile profile, EasyInstallSettings settings, int generation = 2) =>
        new(profile, settings, generation) { PasswordSalt = Salt };
}
