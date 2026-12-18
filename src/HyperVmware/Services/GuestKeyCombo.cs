namespace HyperVmware.Services;

/// <summary>
/// A key combination that the console sends to the guest from the VM > Send Key menu. The host keeps some
/// of these combinations for itself (for example Ctrl+Alt+Del and Print Screen), so the user cannot type them.
/// The keys are PC/AT scan codes (set 1). A key with the 0xE0 prefix has the bit <see cref="Extended"/>.
/// </summary>
/// <param name="Name">The menu text, for example "Ctrl+Alt+F1".</param>
/// <param name="Keys">The keys, in the order that they are pushed. They are released in the opposite order.</param>
public sealed record GuestKeyCombo(string Name, IReadOnlyList<ushort> Keys)
{
    /// <summary>The bit that marks a key with the 0xE0 prefix.</summary>
    public const ushort Extended = 0xE000;

    /// <summary>The scan code bit that marks a key release.</summary>
    private const byte Break = 0x80;

    /// <summary>The scan code of the left Ctrl key.</summary>
    private const ushort Ctrl = 0x1D;

    /// <summary>The scan code of the left Alt key.</summary>
    private const ushort Alt = 0x38;

    /// <summary>The scan codes of F1 to F12. F11 and F12 are not next to F10 in set 1.</summary>
    private static readonly ushort[] FunctionKeys = [0x3B, 0x3C, 0x3D, 0x3E, 0x3F, 0x40, 0x41, 0x42, 0x43, 0x44, 0x57, 0x58];

    /// <summary>The combinations of the Send Key menu, in menu order.</summary>
    public static IReadOnlyList<GuestKeyCombo> All { get; } = BuildAll();

    /// <summary>
    /// Gives the scan codes that push the keys in order and release them in the opposite order.
    /// This is the input of Msvm_Keyboard.TypeScancodes.
    /// </summary>
    /// <returns>The scan code bytes.</returns>
    public byte[] ToScancodes()
    {
        int extended = 0;
        foreach (ushort key in Keys)
        {
            if ((key & Extended) != 0)
            {
                extended++;
            }
        }

        var codes = new byte[(Keys.Count + extended) * 2];
        int i = 0;
        foreach (ushort key in Keys)
        {
            i = Write(codes, i, key, release: false);
        }

        for (int k = Keys.Count - 1; k >= 0; k--)
        {
            i = Write(codes, i, Keys[k], release: true);
        }

        return codes;
    }

    /// <summary>Gives the menu text.</summary>
    /// <returns>The name.</returns>
    public override string ToString() => Name;

    /// <summary>
    /// Writes the scan code of one key push or release, with the 0xE0 prefix for an extended key.
    /// </summary>
    /// <param name="codes">The output.</param>
    /// <param name="index">The next free index.</param>
    /// <param name="key">The key.</param>
    /// <param name="release">True for a release.</param>
    /// <returns>The next free index after the written bytes.</returns>
    private static int Write(byte[] codes, int index, ushort key, bool release)
    {
        if ((key & Extended) != 0)
        {
            codes[index++] = 0xE0;
        }

        byte code = (byte)(key & 0x7F);
        codes[index++] = release ? (byte)(code | Break) : code;
        return index;
    }

    /// <summary>
    /// Makes the list of combinations: Ctrl+Alt+F1 to F12 (Linux virtual terminals), Ctrl+Alt+Backspace,
    /// Ctrl+Alt+Del, Print Screen, Alt+Print Screen and the Windows logo key.
    /// </summary>
    /// <returns>The list.</returns>
    private static GuestKeyCombo[] BuildAll()
    {
        const ushort Backspace = 0x0E, Delete = Extended | 0x53, PrintScreen = Extended | 0x37, Windows = Extended | 0x5B;
        var list = new List<GuestKeyCombo>(FunctionKeys.Length + 5);
        for (int f = 0; f < FunctionKeys.Length; f++)
        {
            list.Add(new GuestKeyCombo($"Ctrl+Alt+F{f + 1}", [Ctrl, Alt, FunctionKeys[f]]));
        }

        list.Add(new GuestKeyCombo("Ctrl+Alt+Backspace", [Ctrl, Alt, Backspace]));
        list.Add(new GuestKeyCombo("Ctrl+Alt+Del", [Ctrl, Alt, Delete]));
        list.Add(new GuestKeyCombo("Print Screen", [PrintScreen]));
        list.Add(new GuestKeyCombo("Alt+Print Screen", [Alt, PrintScreen]));
        list.Add(new GuestKeyCombo("Windows Logo Key", [Windows]));
        return list.ToArray();
    }
}
