using System.IO.Enumeration;

namespace HyperVmware.Services.HostFiles;

/// <summary>
/// One file type of a file dialog. It reads the filter text of the Windows file dialogs, so that the same text works for both dialogs.
/// </summary>
/// <param name="Text">The text to show, for example "Disc images (*.iso)".</param>
/// <param name="Patterns">The name patterns, for example "*.iso".</param>
public sealed record HostFileFilter(string Text, IReadOnlyList<string> Patterns)
{
    /// <summary>A filter that shows all the files.</summary>
    public static HostFileFilter All { get; } = new("All files (*.*)", new[] { "*" });

    /// <summary>
    /// Reads the filter text of a Windows file dialog.
    /// </summary>
    /// <param name="filter">The filter text, for example "Disc images (*.iso)|*.iso|All files (*.*)|*.*".</param>
    /// <returns>The file types. A text without a pair gives <see cref="All"/>.</returns>
    public static IReadOnlyList<HostFileFilter> Parse(string filter)
    {
        string[] parts = filter.Split('|');
        var result = new List<HostFileFilter>(parts.Length / 2);
        for (int i = 0; i + 1 < parts.Length; i += 2)
        {
            result.Add(new HostFileFilter(parts[i], parts[i + 1].Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)));
        }

        return result.Count > 0 ? result : new[] { All };
    }

    /// <summary>
    /// Tells if a file has this type.
    /// </summary>
    /// <param name="fileName">The file name.</param>
    /// <returns>True when a pattern agrees with the name.</returns>
    public bool Matches(string fileName) =>
        Patterns.Any(p => p == "*.*" || FileSystemName.MatchesSimpleExpression(p, fileName, ignoreCase: true));

    /// <summary>
    /// Gives the text, so that a combo box without a template shows it.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString() => Text;
}
