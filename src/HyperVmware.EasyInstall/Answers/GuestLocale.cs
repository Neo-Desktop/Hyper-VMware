using System.Globalization;

namespace HyperVmware.EasyInstall.Answers;

/// <summary>
/// The language, keyboard and time zone of a new guest, in the formats of Windows and Linux.
/// Easy Install copies them from the host, as VMware Workstation does.
/// </summary>
/// <param name="WindowsLanguage">The Windows language tag, for example "en-US".</param>
/// <param name="WindowsInputLocale">The Windows input locale, for example "0409:00000409".</param>
/// <param name="WindowsTimeZone">The Windows time zone identifier, for example "Pacific Standard Time".</param>
/// <param name="LinuxLocale">The Linux locale, for example "en_US.UTF-8".</param>
/// <param name="LinuxKeyboard">The X keyboard layout, for example "us".</param>
/// <param name="IanaTimeZone">The IANA time zone, for example "America/Los_Angeles".</param>
public sealed record GuestLocale(
    string WindowsLanguage,
    string WindowsInputLocale,
    string WindowsTimeZone,
    string LinuxLocale,
    string LinuxKeyboard,
    string IanaTimeZone)
{
    /// <summary>The X keyboard layouts for some countries. Other countries use "us".</summary>
    private static readonly Dictionary<string, string> KeyboardByRegion = new(StringComparer.OrdinalIgnoreCase)
    {
        ["GB"] = "gb", ["IE"] = "ie", ["DE"] = "de", ["AT"] = "at", ["CH"] = "ch", ["FR"] = "fr",
        ["BE"] = "be", ["ES"] = "es", ["IT"] = "it", ["PT"] = "pt", ["BR"] = "br", ["NL"] = "us",
        ["SE"] = "se", ["NO"] = "no", ["DK"] = "dk", ["FI"] = "fi", ["PL"] = "pl", ["CZ"] = "cz",
        ["HU"] = "hu", ["RU"] = "ru", ["JP"] = "jp", ["KR"] = "kr", ["CA"] = "us", ["LA"] = "latam",
        ["MX"] = "latam", ["AR"] = "latam", ["TR"] = "tr", ["GR"] = "gr", ["IL"] = "il",
    };

    /// <summary>The locale to use when the host data is not usable.</summary>
    public static GuestLocale Default { get; } = new("en-US", "0409:00000409", "UTC", "en_US.UTF-8", "us", "Etc/UTC");

    /// <summary>
    /// Makes the guest locale from the culture and the time zone of the host.
    /// </summary>
    /// <param name="culture">The culture of the host, for example <see cref="CultureInfo.CurrentCulture"/>.</param>
    /// <param name="timeZone">The time zone of the host, for example <see cref="TimeZoneInfo.Local"/>.</param>
    /// <returns>The guest locale.</returns>
    public static GuestLocale FromHost(CultureInfo culture, TimeZoneInfo timeZone)
    {
        if (culture.Name.Length == 0 || !culture.Name.Contains('-'))
        {
            return Default with { WindowsTimeZone = WindowsZone(timeZone), IanaTimeZone = IanaZone(timeZone) };
        }

        string region = culture.Name[(culture.Name.LastIndexOf('-') + 1)..];
        int layout = culture.KeyboardLayoutId is > 0 and <= 0xFFFF ? culture.KeyboardLayoutId : 0x0409;
        return new GuestLocale(
            culture.Name,
            $"{layout:x4}:{layout:x8}",
            WindowsZone(timeZone),
            culture.Name.Replace('-', '_') + ".UTF-8",
            KeyboardByRegion.GetValueOrDefault(region, "us"),
            IanaZone(timeZone));
    }

    /// <summary>
    /// Gives the Windows identifier of a time zone. On Windows the identifier is already a Windows identifier.
    /// </summary>
    /// <param name="zone">The time zone.</param>
    /// <returns>The Windows identifier, or "UTC" when there is no conversion.</returns>
    private static string WindowsZone(TimeZoneInfo zone)
    {
        if (!zone.HasIanaId)
        {
            return zone.Id;
        }

        return TimeZoneInfo.TryConvertIanaIdToWindowsId(zone.Id, out string? id) ? id : "UTC";
    }

    /// <summary>
    /// Gives the IANA identifier of a time zone.
    /// </summary>
    /// <param name="zone">The time zone.</param>
    /// <returns>The IANA identifier, or "Etc/UTC" when there is no conversion.</returns>
    private static string IanaZone(TimeZoneInfo zone)
    {
        if (zone.HasIanaId)
        {
            return zone.Id == "UTC" ? "Etc/UTC" : zone.Id;
        }

        return TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out string? id) ? id : "Etc/UTC";
    }
}
