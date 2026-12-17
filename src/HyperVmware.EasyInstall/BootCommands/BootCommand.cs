using System.Globalization;
using System.Text;

namespace HyperVmware.EasyInstall.BootCommands;

/// <summary>The kind of one step of a boot command.</summary>
public enum BootStepKind
{
    /// <summary>Type ASCII text.</summary>
    Text,

    /// <summary>Push and release one key.</summary>
    Key,

    /// <summary>Wait some time.</summary>
    Wait,
}

/// <summary>
/// One step of a boot command.
/// </summary>
/// <param name="Kind">The kind of step.</param>
/// <param name="Text">The text to type, for <see cref="BootStepKind.Text"/>.</param>
/// <param name="VirtualKey">The Windows virtual key code, for <see cref="BootStepKind.Key"/>.</param>
/// <param name="Delay">The time to wait, for <see cref="BootStepKind.Wait"/>.</param>
public sealed record BootStep(BootStepKind Kind, string Text, ushort VirtualKey, TimeSpan Delay)
{
    /// <summary>Makes a text step.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The step.</returns>
    public static BootStep TypeText(string text) => new(BootStepKind.Text, text, 0, TimeSpan.Zero);

    /// <summary>Makes a key step.</summary>
    /// <param name="key">The Windows virtual key code.</param>
    /// <returns>The step.</returns>
    public static BootStep PressKey(ushort key) => new(BootStepKind.Key, string.Empty, key, TimeSpan.Zero);

    /// <summary>Makes a wait step.</summary>
    /// <param name="delay">The time to wait.</param>
    /// <returns>The step.</returns>
    public static BootStep WaitFor(TimeSpan delay) => new(BootStepKind.Wait, string.Empty, 0, delay);
}

/// <summary>
/// The keys that Easy Install types at the boot menu of an installer, for example to add "autoinstall"
/// to the kernel command line of Ubuntu. Hyper-V types them through the Msvm_Keyboard class.
/// </summary>
/// <remarks>
/// <para>The text form is the same as the boot_command of HashiCorp Packer. Each character is typed as it is. These tokens are special:</para>
/// <list type="bullet">
/// <item><c>&lt;enter&gt;</c>, <c>&lt;esc&gt;</c>, <c>&lt;tab&gt;</c>, <c>&lt;spacebar&gt;</c>, <c>&lt;bs&gt;</c>, <c>&lt;del&gt;</c>.</item>
/// <item><c>&lt;up&gt;</c>, <c>&lt;down&gt;</c>, <c>&lt;left&gt;</c>, <c>&lt;right&gt;</c>, <c>&lt;home&gt;</c>, <c>&lt;end&gt;</c>, <c>&lt;pageUp&gt;</c>, <c>&lt;pageDown&gt;</c>.</item>
/// <item><c>&lt;f1&gt;</c> to <c>&lt;f12&gt;</c>.</item>
/// <item><c>&lt;wait&gt;</c> (1 second) and <c>&lt;waitN&gt;</c> (N seconds).</item>
/// </list>
/// <para>A "&lt;" that does not start a token is typed as text.</para>
/// </remarks>
public sealed class BootCommand
{
    private static readonly Dictionary<string, ushort> Keys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["enter"] = 0x0D, ["return"] = 0x0D, ["esc"] = 0x1B, ["tab"] = 0x09, ["spacebar"] = 0x20,
        ["bs"] = 0x08, ["del"] = 0x2E, ["up"] = 0x26, ["down"] = 0x28, ["left"] = 0x25, ["right"] = 0x27,
        ["home"] = 0x24, ["end"] = 0x23, ["pageUp"] = 0x21, ["pageDown"] = 0x22,
        ["f1"] = 0x70, ["f2"] = 0x71, ["f3"] = 0x72, ["f4"] = 0x73, ["f5"] = 0x74, ["f6"] = 0x75,
        ["f7"] = 0x76, ["f8"] = 0x77, ["f9"] = 0x78, ["f10"] = 0x79, ["f11"] = 0x7A, ["f12"] = 0x7B,
    };

    /// <summary>
    /// Makes a boot command from its text form and its steps.
    /// </summary>
    /// <param name="source">The text form, for example "&lt;wait5&gt;c&lt;enter&gt;".</param>
    /// <param name="steps">The steps of the text form.</param>
    private BootCommand(string source, IReadOnlyList<BootStep> steps)
    {
        Source = source;
        Steps = steps;
    }

    /// <summary>A boot command with no steps.</summary>
    public static BootCommand None { get; } = new(string.Empty, Array.Empty<BootStep>());

    /// <summary>The text form of the command.</summary>
    public string Source { get; }

    /// <summary>The steps, in order. Text between tokens is one step.</summary>
    public IReadOnlyList<BootStep> Steps { get; }

    /// <summary>True when the command has no steps.</summary>
    public bool IsEmpty => Steps.Count == 0;

    /// <summary>The total wait time of the command.</summary>
    public TimeSpan TotalWait => Steps.Aggregate(TimeSpan.Zero, (sum, s) => sum + s.Delay);

    /// <summary>
    /// Reads the text form of a boot command.
    /// </summary>
    /// <param name="source">The text form.</param>
    /// <returns>The command.</returns>
    /// <exception cref="ArgumentException">The text has a character that is not printable ASCII.</exception>
    public static BootCommand Parse(string source)
    {
        var steps = new List<BootStep>();
        var text = new StringBuilder();

        void FlushText()
        {
            if (text.Length > 0)
            {
                steps.Add(BootStep.TypeText(text.ToString()));
                text.Clear();
            }
        }

        int i = 0;
        while (i < source.Length)
        {
            char c = source[i];
            int close = c == '<' ? source.IndexOf('>', i + 1) : -1;
            if (close > i && TryToken(source[(i + 1)..close], out BootStep? step))
            {
                FlushText();
                steps.Add(step!);
                i = close + 1;
                continue;
            }

            if (c is < ' ' or > '~')
            {
                throw new ArgumentException($"The boot command has a character that is not printable ASCII at position {i}.", nameof(source));
            }

            text.Append(c);
            i++;
        }

        FlushText();
        return new BootCommand(source, steps);
    }

    /// <summary>
    /// Reads one token, without its angle brackets.
    /// </summary>
    /// <param name="token">The token, for example "wait5" or "enter".</param>
    /// <param name="step">The step of the token.</param>
    /// <returns>True when the token is known.</returns>
    private static bool TryToken(string token, out BootStep? step)
    {
        if (Keys.TryGetValue(token, out ushort key))
        {
            step = BootStep.PressKey(key);
            return true;
        }

        if (token.StartsWith("wait", StringComparison.OrdinalIgnoreCase))
        {
            string number = token[4..];
            if (number.Length == 0)
            {
                step = BootStep.WaitFor(TimeSpan.FromSeconds(1));
                return true;
            }

            if (int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) && seconds <= 600)
            {
                step = BootStep.WaitFor(TimeSpan.FromSeconds(seconds));
                return true;
            }
        }

        step = null;
        return false;
    }

    /// <inheritdoc />
    public override string ToString() => Source;
}
