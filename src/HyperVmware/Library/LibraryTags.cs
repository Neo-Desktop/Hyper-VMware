using System.Text;

namespace HyperVmware.Library;

/// <summary>
/// Rules for tag text. A tag is a short label, for example "web" or "test lab".
/// </summary>
public static class LibraryTags
{
    /// <summary>The maximum number of characters in a tag.</summary>
    public const int MaxLength = 40;

    /// <summary>The characters that separate tags in the text that the user types.</summary>
    private static readonly char[] Separators = { ',', ';' };

    /// <summary>
    /// Divides the text that the user types into tags. Commas and semicolons separate the tags.
    /// </summary>
    /// <param name="text">The text, for example "web, prod; test lab".</param>
    /// <returns>The clean tags, without duplicates, in sort order.</returns>
    public static IReadOnlyList<string> Parse(string? text)
    {
        return string.IsNullOrWhiteSpace(text) ? Array.Empty<string>() : Normalize(text.Split(Separators));
    }

    /// <summary>
    /// Makes the text for a tag list, for example "prod, web". <see cref="Parse"/> reads this text back.
    /// </summary>
    /// <param name="tags">The tags.</param>
    /// <returns>The tags with ", " between them.</returns>
    public static string Format(IEnumerable<string> tags) => string.Join(", ", tags);

    /// <summary>
    /// Cleans each tag, removes empty tags and duplicates (case is ignored, the first form stays), and sorts the tags.
    /// </summary>
    /// <param name="tags">The tags.</param>
    /// <returns>The clean tags in sort order.</returns>
    public static IReadOnlyList<string> Normalize(IEnumerable<string> tags)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (string tag in tags)
        {
            string clean = Clean(tag);
            if (clean.Length > 0 && seen.Add(clean))
            {
                result.Add(clean);
            }
        }

        result.Sort(StringComparer.CurrentCultureIgnoreCase);
        return result;
    }

    /// <summary>
    /// Cleans one tag: removes the separators, changes each run of white space to one space,
    /// removes the spaces at the start and at the end, and cuts the tag to <see cref="MaxLength"/> characters.
    /// </summary>
    /// <param name="tag">The tag.</param>
    /// <returns>The clean tag. An empty string when no text stays.</returns>
    public static string Clean(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(Math.Min(tag.Length, MaxLength));
        bool space = false;
        foreach (char c in tag)
        {
            if (char.IsWhiteSpace(c) || Array.IndexOf(Separators, c) >= 0 || char.IsControl(c))
            {
                space = builder.Length > 0;
                continue;
            }

            if (space)
            {
                builder.Append(' ');
                space = false;
            }

            builder.Append(c);
            if (builder.Length >= MaxLength)
            {
                break;
            }
        }

        return builder.ToString().TrimEnd();
    }
}
