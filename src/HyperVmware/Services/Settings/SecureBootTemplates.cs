namespace HyperVmware.Services.Settings;

/// <summary>
/// The secure boot templates that Hyper-V has as standard, and their display names.
/// </summary>
public static class SecureBootTemplates
{
    /// <summary>The template for Windows guests.</summary>
    public const string MicrosoftWindows = "1734c6e8-3154-4dda-ba5f-a874cc483422";

    /// <summary>The template for Linux and other guests that use the Microsoft UEFI certificate authority.</summary>
    public const string MicrosoftUefiCa = "272e7447-90a4-4563-a4b9-8e4ab00526ce";

    /// <summary>The known templates, keyed by GUID text.</summary>
    public static IReadOnlyDictionary<string, string> Known { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [MicrosoftWindows] = "Microsoft Windows",
        [MicrosoftUefiCa] = "Microsoft UEFI Certificate Authority",
    };

    /// <summary>
    /// Makes a template GUID text the same form for all sources: lower case, without braces.
    /// </summary>
    /// <param name="id">The GUID text, with or without braces.</param>
    /// <returns>The normal GUID text, or the input text when it is not a GUID.</returns>
    public static string Normalize(string? id) =>
        Guid.TryParse(id, out Guid guid) ? guid.ToString("D") : id ?? string.Empty;

    /// <summary>
    /// Gives the display name of a template.
    /// </summary>
    /// <param name="id">The template GUID text.</param>
    /// <returns>The name, or the GUID when the template is not known.</returns>
    public static string DisplayName(string id) =>
        Known.TryGetValue(Normalize(id), out string? name) ? name : Normalize(id);
}
