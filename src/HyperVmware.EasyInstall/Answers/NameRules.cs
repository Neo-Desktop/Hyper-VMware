using System.Text;
using System.Text.RegularExpressions;

namespace HyperVmware.EasyInstall.Answers;

/// <summary>
/// The rules for the names that go into the answer files: computer names and user names.
/// </summary>
public static class NameRules
{
    /// <summary>The maximum length of a Windows computer name (NetBIOS name).</summary>
    public const int MaxWindowsComputerName = 15;

    /// <summary>The maximum length of a Linux host name label.</summary>
    public const int MaxLinuxHostName = 63;

    private static readonly Regex HostLabel = new("^[A-Za-z0-9]([A-Za-z0-9-]*[A-Za-z0-9])?$", RegexOptions.CultureInvariant);
    private static readonly Regex LinuxUser = new("^[a-z_][a-z0-9_-]{0,31}$", RegexOptions.CultureInvariant);

    /// <summary>The user names that Linux installers do not accept, because the system uses them.</summary>
    private static readonly HashSet<string> ReservedLinuxUsers = new(StringComparer.Ordinal)
    {
        "root", "daemon", "bin", "sys", "sync", "games", "man", "lp", "mail", "news", "uucp", "proxy",
        "www-data", "backup", "list", "irc", "nobody", "systemd-network", "admin", "adm", "wheel", "sudo",
    };

    /// <summary>The user names that Windows does not accept for a new local account.</summary>
    private static readonly HashSet<string> ReservedWindowsUsers = new(StringComparer.OrdinalIgnoreCase)
    {
        "Administrator", "Guest", "DefaultAccount", "WDAGUtilityAccount", "System", "Administrators", "Users",
    };

    /// <summary>
    /// Tells if a name is a valid Windows computer name: 1 to 15 letters, digits and hyphens, not only digits.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>True when the name is valid.</returns>
    public static bool IsValidWindowsComputerName(string name) =>
        name.Length <= MaxWindowsComputerName && HostLabel.IsMatch(name) && !name.All(char.IsAsciiDigit);

    /// <summary>
    /// Tells if a name is a valid Linux host name label: 1 to 63 letters, digits and hyphens.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>True when the name is valid.</returns>
    public static bool IsValidLinuxHostName(string name) =>
        name.Length <= MaxLinuxHostName && HostLabel.IsMatch(name);

    /// <summary>
    /// Tells if a name is a valid new Linux user name: lowercase, starts with a letter or "_", and is not a system name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>True when the name is valid.</returns>
    public static bool IsValidLinuxUserName(string name) =>
        LinuxUser.IsMatch(name) && !ReservedLinuxUsers.Contains(name);

    /// <summary>
    /// Tells if a name is a valid new Windows local account name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>True when the name is valid.</returns>
    public static bool IsValidWindowsUserName(string name) =>
        name.Length is > 0 and <= 20
        && name.Trim() == name
        && name.IndexOfAny("\"/\\[]:;|=,+*?<>@".ToCharArray()) < 0
        && !name.All(c => c == '.' || c == ' ')
        && !ReservedWindowsUsers.Contains(name);

    /// <summary>
    /// Makes a computer name from a virtual machine name, for example "Windows 11 Test" to "WINDOWS-11-TEST".
    /// </summary>
    /// <param name="vmName">The virtual machine name.</param>
    /// <param name="maxLength">The maximum length: 15 for Windows, 63 for Linux.</param>
    /// <returns>A valid name. "GUEST" when the virtual machine name has no usable characters.</returns>
    public static string MakeComputerName(string vmName, int maxLength)
    {
        var builder = new StringBuilder(maxLength);
        foreach (char c in vmName.Trim())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                builder.Append(c);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }

            if (builder.Length == maxLength)
            {
                break;
            }
        }

        string name = builder.ToString().Trim('-');
        if (name.Length == 0 || name.All(char.IsAsciiDigit))
        {
            name = "GUEST" + name;
        }

        name = name.Length > maxLength ? name[..maxLength].TrimEnd('-') : name;
        return maxLength == MaxWindowsComputerName ? name.ToUpperInvariant() : name.ToLowerInvariant();
    }

    /// <summary>
    /// Makes a Linux user name from a full name, for example "Ada Lovelace" to "ada".
    /// </summary>
    /// <param name="fullName">The full name.</param>
    /// <returns>A valid user name. "user" when the full name has no usable characters.</returns>
    public static string MakeLinuxUserName(string fullName)
    {
        string first = fullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        string name = new string(first.ToLowerInvariant().Where(c => c is >= 'a' and <= 'z' or >= '0' and <= '9').Take(32).ToArray());
        if (name.Length == 0 || !char.IsAsciiLetterLower(name[0]))
        {
            name = "user" + name;
        }

        name = name.Length > 32 ? name[..32] : name;
        return IsValidLinuxUserName(name) ? name : "user";
    }
}
