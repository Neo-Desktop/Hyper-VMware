using System.Text;

namespace HyperVmware.Services;

/// <summary>
/// One step of typed text: a run of printable ASCII characters, or one key push.
/// </summary>
/// <param name="Text">The characters to type, or null when the step is a key.</param>
/// <param name="VirtualKey">The Windows virtual-key code to push and release. Zero when the step is text.</param>
public readonly record struct TypedTextStep(string? Text, int VirtualKey)
{
    /// <summary>True when the step pushes one key. False when the step types <see cref="Text"/>.</summary>
    public bool IsKey => Text is null;

    /// <summary>
    /// Makes a step that types characters.
    /// </summary>
    /// <param name="text">The printable ASCII characters.</param>
    /// <returns>The step.</returns>
    public static TypedTextStep Chars(string text) => new(text, 0);

    /// <summary>
    /// Makes a step that pushes and releases one key.
    /// </summary>
    /// <param name="virtualKey">The Windows virtual-key code.</param>
    /// <returns>The step.</returns>
    public static TypedTextStep Key(int virtualKey) => new(null, virtualKey);
}

/// <summary>
/// Text from the host clipboard, changed into the steps that the Hyper-V keyboard can type.
/// The Hyper-V keyboard (Msvm_Keyboard.TypeText) types printable ASCII characters only. So this class
/// changes each line break to the Enter key, each tab to the Tab key, and common typographic characters
/// (for example curly quotes and dashes) to their ASCII forms. It removes all other characters and counts them.
/// This is the "Type clipboard text" command of Hyper-V Virtual Machine Connection.
/// </summary>
public sealed class GuestKeyboardText
{
    /// <summary>The maximum number of characters in one text step. Short steps let the user stop a long text.</summary>
    public const int DefaultChunkLength = 256;

    /// <summary>The Windows virtual-key code of the Tab key (VK_TAB).</summary>
    public const int TabKey = 0x09;

    /// <summary>The Windows virtual-key code of the Enter key (VK_RETURN).</summary>
    public const int EnterKey = 0x0D;

    /// <summary>
    /// Makes the result. Use <see cref="Plan"/> to make an instance.
    /// </summary>
    /// <param name="steps">The steps in order.</param>
    /// <param name="typedCount">The number of characters and keys that the steps type.</param>
    /// <param name="skippedCount">The number of characters that the keyboard cannot type.</param>
    private GuestKeyboardText(IReadOnlyList<TypedTextStep> steps, int typedCount, int skippedCount)
    {
        Steps = steps;
        TypedCount = typedCount;
        SkippedCount = skippedCount;
    }

    /// <summary>The steps in order.</summary>
    public IReadOnlyList<TypedTextStep> Steps { get; }

    /// <summary>The number of characters and keys that the steps type. A Windows line break (CR LF) counts as one.</summary>
    public int TypedCount { get; }

    /// <summary>The number of characters that the keyboard cannot type. They are not in <see cref="Steps"/>.</summary>
    public int SkippedCount { get; }

    /// <summary>True when there is nothing to type.</summary>
    public bool IsEmpty => Steps.Count == 0;

    /// <summary>
    /// Changes a text into typing steps, in one pass over the text.
    /// CR LF, CR and LF each give one Enter key. A tab gives one Tab key.
    /// Printable ASCII characters go into text steps of at most <paramref name="chunkLength"/> characters.
    /// </summary>
    /// <param name="text">The text, for example from the clipboard. Null is the same as an empty text.</param>
    /// <param name="chunkLength">The maximum number of characters in one text step.</param>
    /// <returns>The steps and the counts.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="chunkLength"/> is less than 1.</exception>
    public static GuestKeyboardText Plan(string? text, int chunkLength = DefaultChunkLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(chunkLength, 1);
        if (string.IsNullOrEmpty(text))
        {
            return new GuestKeyboardText(Array.Empty<TypedTextStep>(), 0, 0);
        }

        var steps = new List<TypedTextStep>();
        var run = new StringBuilder(Math.Min(text.Length, chunkLength));
        int typed = 0, skipped = 0;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            int key = c switch
            {
                '\t' => TabKey,
                '\r' or '\n' => EnterKey,
                _ => 0,
            };

            if (key != 0)
            {
                Flush(steps, run);
                steps.Add(TypedTextStep.Key(key));
                typed++;

                // A Windows line break is two characters, but it is one push of Enter.
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                continue;
            }

            char ascii = ToAscii(c);
            if (ascii == '\0')
            {
                // A surrogate pair is one character for the user: count it one time.
                if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    i++;
                }

                skipped++;
                continue;
            }

            run.Append(ascii);
            typed++;
            if (run.Length == chunkLength)
            {
                Flush(steps, run);
            }
        }

        Flush(steps, run);
        return new GuestKeyboardText(steps, typed, skipped);
    }

    /// <summary>
    /// Gives the printable ASCII form of a character. Common typographic characters change to their ASCII forms.
    /// </summary>
    /// <param name="c">The character. It is not a tab or a line break.</param>
    /// <returns>The ASCII character, or '\0' when the keyboard cannot type the character.</returns>
    public static char ToAscii(char c) => c switch
    {
        >= ' ' and <= '~' => c,
        '\u00A0' or '\u2007' or '\u202F' => ' ',
        '\u2018' or '\u2019' or '\u201A' or '\u2032' => '\'',
        '\u201C' or '\u201D' or '\u201E' or '\u2033' => '"',
        '\u2010' or '\u2011' or '\u2012' or '\u2013' or '\u2014' or '\u2212' => '-',
        _ => '\0',
    };

    /// <summary>
    /// Adds the collected characters as one text step, then clears the collection. An empty collection adds nothing.
    /// </summary>
    /// <param name="steps">The steps.</param>
    /// <param name="run">The collected characters.</param>
    private static void Flush(List<TypedTextStep> steps, StringBuilder run)
    {
        if (run.Length > 0)
        {
            steps.Add(TypedTextStep.Chars(run.ToString()));
            run.Clear();
        }
    }
}
