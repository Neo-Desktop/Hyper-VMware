namespace HyperVmware.Library;

/// <summary>
/// The power state groups that the search can find with "state:".
/// </summary>
[Flags]
public enum LibraryStateKind
{
    /// <summary>No group.</summary>
    None = 0,

    /// <summary>Running.</summary>
    On = 1,

    /// <summary>Off.</summary>
    Off = 2,

    /// <summary>Suspended (saved).</summary>
    Suspended = 4,

    /// <summary>Paused.</summary>
    Paused = 8,

    /// <summary>Changes state now, for example starting or saving.</summary>
    Busy = 16,
}

/// <summary>
/// The data of a virtual machine that the library search examines. The folder and the tags come from <see cref="VmLibrary"/>.
/// </summary>
public interface ILibrarySearchable
{
    /// <summary>The virtual machine GUID.</summary>
    string Id { get; }

    /// <summary>The display name.</summary>
    string Name { get; }

    /// <summary>The notes text. An empty string when there are no notes.</summary>
    string Notes { get; }

    /// <summary>The power state group.</summary>
    LibraryStateKind StateKind { get; }
}

/// <summary>
/// A search of the library. It reads the text from the search box once, then examines many virtual machines quickly.
/// </summary>
/// <remarks>
/// Syntax. Case is ignored. A virtual machine must agree with all the terms.
/// <list type="table">
/// <item><term><c>web</c></term><description>The name, the notes, a tag or the folder path contains "web".</description></item>
/// <item><term><c>"web server"</c></term><description>Quotes keep the spaces in one term.</description></item>
/// <item><term><c>name:web</c></term><description>The name contains "web".</description></item>
/// <item><term><c>tag:prod</c></term><description>A tag starts with "prod".</description></item>
/// <item><term><c>folder:lab</c></term><description>The folder path contains "lab".</description></item>
/// <item><term><c>notes:backup</c></term><description>The notes contain "backup".</description></item>
/// <item><term><c>state:on</c> or <c>is:on</c></term><description>The power state. Values: on (running), off (stopped), suspended (saved), paused, busy.</description></item>
/// <item><term><c>-term</c></term><description>A minus sign before a term finds the virtual machines that do not agree with it.</description></item>
/// </list>
/// </remarks>
public sealed class LibraryQuery
{
    /// <summary>The words for each power state group. A word that starts with the typed value selects its group.</summary>
    private static readonly (string Word, LibraryStateKind Kind)[] StateWords =
    {
        ("on", LibraryStateKind.On),
        ("running", LibraryStateKind.On),
        ("powered on", LibraryStateKind.On),
        ("off", LibraryStateKind.Off),
        ("stopped", LibraryStateKind.Off),
        ("powered off", LibraryStateKind.Off),
        ("suspended", LibraryStateKind.Suspended),
        ("saved", LibraryStateKind.Suspended),
        ("paused", LibraryStateKind.Paused),
        ("busy", LibraryStateKind.Busy),
        ("changing", LibraryStateKind.Busy),
    };

    private readonly Term[] _terms;

    /// <summary>
    /// Makes a query that finds all virtual machines.
    /// </summary>
    private LibraryQuery(Term[] terms, string text)
    {
        _terms = terms;
        Text = text;
    }

    /// <summary>The query that finds all virtual machines.</summary>
    public static LibraryQuery All { get; } = new(Array.Empty<Term>(), string.Empty);

    /// <summary>The text that the query was made from.</summary>
    public string Text { get; }

    /// <summary>True when the query has no terms and finds all virtual machines.</summary>
    public bool IsEmpty => _terms.Length == 0;

    /// <summary>
    /// The fields that a term examines.
    /// </summary>
    private enum Field
    {
        Any,
        Name,
        Tag,
        Folder,
        Notes,
        State,
    }

    /// <summary>
    /// Reads the text from the search box.
    /// </summary>
    /// <param name="text">The text. Null or white space gives <see cref="All"/>.</param>
    /// <returns>The query.</returns>
    public static LibraryQuery Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return All;
        }

        var terms = new List<Term>();
        foreach (string token in Tokenize(text))
        {
            if (ParseTerm(token) is { } term)
            {
                terms.Add(term);
            }
        }

        return terms.Count == 0 ? All : new LibraryQuery(terms.ToArray(), text.Trim());
    }

    /// <summary>
    /// Tells if a virtual machine agrees with all the terms.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="tags">The tags of the virtual machine.</param>
    /// <param name="folderPath">The folder path of the virtual machine. An empty string for the top level.</param>
    /// <returns>True when the virtual machine agrees with all the terms.</returns>
    public bool Matches(ILibrarySearchable vm, IReadOnlyList<string> tags, string folderPath)
    {
        foreach (Term term in _terms)
        {
            if (TermMatches(term, vm, tags, folderPath) == term.Negate)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Tells if a virtual machine agrees with one term, before the minus sign is applied.
    /// </summary>
    /// <param name="term">The term.</param>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="tags">The tags.</param>
    /// <param name="folderPath">The folder path.</param>
    /// <returns>True when the field contains the value.</returns>
    private static bool TermMatches(in Term term, ILibrarySearchable vm, IReadOnlyList<string> tags, string folderPath)
    {
        const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;
        switch (term.Field)
        {
            case Field.Name:
                return vm.Name.Contains(term.Value, IgnoreCase);
            case Field.Notes:
                return vm.Notes.Contains(term.Value, IgnoreCase);
            case Field.Folder:
                return folderPath.Contains(term.Value, IgnoreCase);
            case Field.State:
                return (vm.StateKind & term.States) != 0;
            case Field.Tag:
                for (int i = 0; i < tags.Count; i++)
                {
                    if (tags[i].StartsWith(term.Value, IgnoreCase))
                    {
                        return true;
                    }
                }

                return false;
            default:
                if (vm.Name.Contains(term.Value, IgnoreCase) || vm.Notes.Contains(term.Value, IgnoreCase) || folderPath.Contains(term.Value, IgnoreCase))
                {
                    return true;
                }

                for (int i = 0; i < tags.Count; i++)
                {
                    if (tags[i].Contains(term.Value, IgnoreCase))
                    {
                        return true;
                    }
                }

                return false;
        }
    }

    /// <summary>
    /// Divides the text into tokens at white space. Text in double quotes stays in one token, without the quotes.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The tokens.</returns>
    private static IEnumerable<string> Tokenize(string text)
    {
        var current = new System.Text.StringBuilder();
        bool quoted = false;
        foreach (char c in text)
        {
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (current.Length > 0)
                {
                    yield return current.ToString();
                    current.Clear();
                }
            }
            else
            {
                current.Append(c);
            }
        }

        if (current.Length > 0)
        {
            yield return current.ToString();
        }
    }

    /// <summary>
    /// Reads one token: an optional minus sign, an optional field name with a colon, and the value.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The term, or null when the token has no value (for example "-" or "tag:").</returns>
    private static Term? ParseTerm(string token)
    {
        bool negate = token[0] == '-';
        string body = negate ? token[1..] : token;

        Field field = Field.Any;
        int colon = body.IndexOf(':');
        if (colon > 0)
        {
            Field? named = body[..colon].ToLowerInvariant() switch
            {
                "name" => Field.Name,
                "tag" or "tags" => Field.Tag,
                "folder" or "in" => Field.Folder,
                "notes" or "note" => Field.Notes,
                "state" or "is" => Field.State,
                _ => null,
            };

            if (named is not null)
            {
                field = named.Value;
                body = body[(colon + 1)..];
            }
        }

        body = body.Trim();
        if (body.Length == 0)
        {
            return null;
        }

        LibraryStateKind states = field == Field.State ? StatesFor(body) : LibraryStateKind.None;
        return new Term(field, body, negate, states);
    }

    /// <summary>
    /// Finds the power state groups for a typed value. A group is selected when one of its words starts with the value.
    /// </summary>
    /// <param name="value">The typed value, for example "sus".</param>
    /// <returns>The groups. <see cref="LibraryStateKind.None"/> when no word agrees, so that the term finds nothing.</returns>
    private static LibraryStateKind StatesFor(string value)
    {
        LibraryStateKind kinds = LibraryStateKind.None;
        foreach ((string word, LibraryStateKind kind) in StateWords)
        {
            if (word.StartsWith(value, StringComparison.OrdinalIgnoreCase))
            {
                kinds |= kind;
            }
        }

        return kinds;
    }

    /// <summary>
    /// One search term.
    /// </summary>
    /// <param name="Field">The field to examine.</param>
    /// <param name="Value">The text to find.</param>
    /// <param name="Negate">True when the term had a minus sign.</param>
    /// <param name="States">For <see cref="Field.State"/>: the groups to find.</param>
    private readonly record struct Term(Field Field, string Value, bool Negate, LibraryStateKind States);
}
