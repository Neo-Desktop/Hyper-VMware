using System.Globalization;
using System.Reflection;

namespace HyperVmware.Services.Updates;

/// <summary>
/// A version of the application in Semantic Versioning 2.0 form, for example <c>1.2.0</c>, <c>1.2.0-rc.1</c> or
/// <c>0.1.0-nightly.20261217+0f3c2e1</c>.
/// </summary>
/// <remarks>
/// The release workflows set the version (see docs/RELEASES.md). A nightly build has the pre-release part
/// <c>nightly.YYYYMMDD</c>, so it sorts before the release with the same numbers. The build part after "+" is the commit.
/// </remarks>
public sealed class AppVersion : IComparable<AppVersion>, IEquatable<AppVersion>
{
    private const string NightlyPrefix = "nightly.";

    private readonly string[] _prerelease;

    /// <summary>
    /// Makes a version from its parts. Use <see cref="TryParse"/> for text.
    /// </summary>
    /// <param name="major">The major number.</param>
    /// <param name="minor">The minor number.</param>
    /// <param name="patch">The patch number.</param>
    /// <param name="prerelease">The pre-release part without "-", or an empty string.</param>
    /// <param name="build">The build part without "+", or an empty string.</param>
    private AppVersion(int major, int minor, int patch, string prerelease, string build)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        Prerelease = prerelease;
        Build = build;
        _prerelease = prerelease.Length == 0 ? Array.Empty<string>() : prerelease.Split('.');
        NightlyDate = ParseNightlyDate(prerelease);
    }

    /// <summary>The major number.</summary>
    public int Major { get; }

    /// <summary>The minor number.</summary>
    public int Minor { get; }

    /// <summary>The patch number.</summary>
    public int Patch { get; }

    /// <summary>The pre-release part, for example "rc.1" or "nightly.20261217". Empty for a release.</summary>
    public string Prerelease { get; }

    /// <summary>The build part, normally the commit. Empty when the version has none. Comparisons ignore it.</summary>
    public string Build { get; }

    /// <summary>The date of a nightly build. Null when the version is not a nightly build.</summary>
    public DateOnly? NightlyDate { get; }

    /// <summary>True when the version is a nightly build.</summary>
    public bool IsNightly => NightlyDate is not null;

    /// <summary>True when the version has a pre-release part.</summary>
    public bool IsPrerelease => Prerelease.Length > 0;

    /// <summary>
    /// Reads the version of an assembly from its informational version, which the build sets from the MSBuild Version.
    /// </summary>
    /// <param name="assembly">The assembly.</param>
    /// <returns>The version, or 0.0.0 when the assembly has no version that can be read.</returns>
    public static AppVersion FromAssembly(Assembly assembly)
    {
        string? text = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString(3);
        return TryParse(text, out AppVersion? version) ? version : new AppVersion(0, 0, 0, string.Empty, string.Empty);
    }

    /// <summary>
    /// Reads a version. A "v" in front is accepted, so that a tag such as "v1.2.0" can be read.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="version">The version, or null when the text is not a version.</param>
    /// <returns>True when the text is a version.</returns>
    public static bool TryParse(string? text, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out AppVersion? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        ReadOnlySpan<char> span = text.AsSpan().Trim();
        if (span.Length > 0 && (span[0] == 'v' || span[0] == 'V'))
        {
            span = span[1..];
        }

        string build = string.Empty;
        int plus = span.IndexOf('+');
        if (plus >= 0)
        {
            build = span[(plus + 1)..].ToString();
            span = span[..plus];
            if (!IsIdentifierList(build))
            {
                return false;
            }
        }

        string prerelease = string.Empty;
        int dash = span.IndexOf('-');
        if (dash >= 0)
        {
            prerelease = span[(dash + 1)..].ToString();
            span = span[..dash];
            if (!IsIdentifierList(prerelease))
            {
                return false;
            }
        }

        Span<int> numbers = stackalloc int[3];
        for (int i = 0; i < 3; i++)
        {
            int dot = span.IndexOf('.');
            ReadOnlySpan<char> part = i < 2 ? (dot < 0 ? ReadOnlySpan<char>.Empty : span[..dot]) : span;
            if (part.IsEmpty || !int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
            {
                return false;
            }

            span = i < 2 ? span[(dot + 1)..] : ReadOnlySpan<char>.Empty;
        }

        version = new AppVersion(numbers[0], numbers[1], numbers[2], prerelease, build);
        return true;
    }

    /// <summary>
    /// Compares two versions by the rules of Semantic Versioning 2.0. The build part is ignored.
    /// </summary>
    /// <param name="other">The other version.</param>
    /// <returns>Less than zero when this version is older, zero when equal, more than zero when newer.</returns>
    public int CompareTo(AppVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        int result = Major.CompareTo(other.Major);
        if (result == 0)
        {
            result = Minor.CompareTo(other.Minor);
        }

        if (result == 0)
        {
            result = Patch.CompareTo(other.Patch);
        }

        return result != 0 ? result : ComparePrerelease(_prerelease, other._prerelease);
    }

    /// <summary>
    /// Tells if two versions have the same precedence. The build part is ignored.
    /// </summary>
    /// <param name="other">The other version.</param>
    /// <returns>True when the versions are equal.</returns>
    public bool Equals(AppVersion? other) => other is not null && CompareTo(other) == 0;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is AppVersion other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Major, Minor, Patch, Prerelease);

    /// <summary>
    /// Gives the version without the build part, for example "1.2.0-rc.1".
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString() =>
        Prerelease.Length == 0 ? $"{Major}.{Minor}.{Patch}" : $"{Major}.{Minor}.{Patch}-{Prerelease}";

    /// <summary>
    /// Tells if the build part of this version and a commit ID start with the same characters.
    /// A short commit ID matches the long ID of the same commit.
    /// </summary>
    /// <param name="commit">The commit ID.</param>
    /// <returns>True when both are known and match. False when either one is unknown or they are different.</returns>
    public bool IsCommit(string? commit)
    {
        if (Build.Length < 7 || string.IsNullOrEmpty(commit) || commit.Length < 7)
        {
            return false;
        }

        int length = Math.Min(Build.Length, commit.Length);
        return string.Compare(Build, 0, commit, 0, length, StringComparison.OrdinalIgnoreCase) == 0;
    }

    /// <summary>
    /// Compares the pre-release parts. A version without a pre-release part is newer than one with a pre-release part.
    /// Numeric identifiers compare as numbers and are older than text identifiers.
    /// </summary>
    /// <param name="left">The identifiers of the first version.</param>
    /// <param name="right">The identifiers of the second version.</param>
    /// <returns>The comparison result.</returns>
    private static int ComparePrerelease(string[] left, string[] right)
    {
        if (left.Length == 0 || right.Length == 0)
        {
            return right.Length.CompareTo(left.Length);
        }

        for (int i = 0; i < Math.Min(left.Length, right.Length); i++)
        {
            bool leftNumber = ulong.TryParse(left[i], NumberStyles.None, CultureInfo.InvariantCulture, out ulong l);
            bool rightNumber = ulong.TryParse(right[i], NumberStyles.None, CultureInfo.InvariantCulture, out ulong r);
            int result = (leftNumber, rightNumber) switch
            {
                (true, true) => l.CompareTo(r),
                (true, false) => -1,
                (false, true) => 1,
                _ => string.CompareOrdinal(left[i], right[i]),
            };
            if (result != 0)
            {
                return result;
            }
        }

        return left.Length.CompareTo(right.Length);
    }

    /// <summary>
    /// Tells if a text is a list of identifiers: letters, digits and hyphens, with a dot between identifiers.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>True when the text is a good identifier list.</returns>
    private static bool IsIdentifierList(string text)
    {
        if (text.Length == 0)
        {
            return false;
        }

        foreach (string identifier in text.Split('.'))
        {
            if (identifier.Length == 0 || !identifier.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Reads the date of a nightly pre-release part, for example "nightly.20261217".
    /// </summary>
    /// <param name="prerelease">The pre-release part.</param>
    /// <returns>The date, or null when the part is not a nightly part.</returns>
    private static DateOnly? ParseNightlyDate(string prerelease) =>
        prerelease.StartsWith(NightlyPrefix, StringComparison.OrdinalIgnoreCase) ? ParseDate(prerelease.AsSpan(NightlyPrefix.Length)) : null;

    /// <summary>
    /// Reads a date in the form YYYYMMDD.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The date, or null when the text is not a date in that form.</returns>
    internal static DateOnly? ParseDate(ReadOnlySpan<char> text) =>
        text.Length == 8 && DateOnly.TryParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date)
            ? date
            : null;
}
