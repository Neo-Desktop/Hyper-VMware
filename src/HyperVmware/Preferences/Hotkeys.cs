namespace HyperVmware.Preferences;

/// <summary>
/// One keyboard shortcut of the application, for the Hotkeys page and for Help > Keyboard Shortcuts.
/// </summary>
/// <param name="Action">What the shortcut does, for example "Enter or exit full screen".</param>
/// <param name="Gesture">The keys, for example "Ctrl+Alt+Enter".</param>
public sealed record KeyboardShortcut(string Action, string Gesture);

/// <summary>
/// The hotkey modifiers and the list of keyboard shortcuts.
/// </summary>
/// <remarks>
/// As in VMware Workstation, the user selects one combination of modifier keys. The application uses that combination
/// for the hotkeys of the console: full screen is the combination plus Enter. The other shortcuts do not change.
/// </remarks>
public static class Hotkeys
{
    /// <summary>
    /// The combinations that the Hotkeys page offers. Ctrl+Win is not offered, because Windows uses Ctrl+Win+Enter for Narrator.
    /// </summary>
    public static IReadOnlyList<HotkeyModifiers> Presets { get; } = new[]
    {
        HotkeyModifiers.Control | HotkeyModifiers.Alt,
        HotkeyModifiers.Control | HotkeyModifiers.Shift | HotkeyModifiers.Alt,
        HotkeyModifiers.Control | HotkeyModifiers.Shift,
    };

    /// <summary>
    /// The shortcuts that do not use the hotkey modifiers. The order is the order of the list in Help > Keyboard Shortcuts.
    /// </summary>
    private static readonly KeyboardShortcut[] FixedShortcuts =
    {
        new("Create a virtual machine", "Ctrl+N"),
        new("Open the virtual machine settings", "Ctrl+D"),
        new("Open the Snapshot Manager", "Ctrl+M"),
        new("Open the preferences", "Ctrl+P"),
        new("Enter or exit Unity", "Ctrl+Shift+U"),
        new("Show or hide the library", "F9"),
        new("Refresh", "F5"),
        new("Open the help", "F1"),
        new("Leave a full screen Remote Desktop console", "Ctrl+Alt+Break"),
    };

    /// <summary>
    /// Tells if a combination can be used: it must have Ctrl and one or more other modifier keys.
    /// A combination with only one key would block normal typing in the guest.
    /// </summary>
    /// <param name="modifiers">The combination.</param>
    /// <returns>True when the combination can be used.</returns>
    public static bool IsValid(HotkeyModifiers modifiers)
    {
        const HotkeyModifiers All = HotkeyModifiers.Alt | HotkeyModifiers.Control | HotkeyModifiers.Shift | HotkeyModifiers.Windows;
        return (modifiers & ~All) == 0
            && modifiers.HasFlag(HotkeyModifiers.Control)
            && modifiers != HotkeyModifiers.Control;
    }

    /// <summary>
    /// Gives the text of a combination in the Windows order: Ctrl, Shift, Alt, Win.
    /// </summary>
    /// <param name="modifiers">The combination.</param>
    /// <returns>The text, for example "Ctrl+Shift+Alt". An empty string when there is no modifier.</returns>
    public static string ToText(HotkeyModifiers modifiers)
    {
        var parts = new List<string>(4);
        if (modifiers.HasFlag(HotkeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Windows))
        {
            parts.Add("Win");
        }

        return string.Join("+", parts);
    }

    /// <summary>
    /// Gives the text of the full screen hotkey.
    /// </summary>
    /// <param name="modifiers">The hotkey modifiers.</param>
    /// <returns>The text, for example "Ctrl+Alt+Enter".</returns>
    public static string FullScreenText(HotkeyModifiers modifiers) => ToText(modifiers) + "+Enter";

    /// <summary>
    /// Tells if the modifier keys that are down contain all the keys of the hotkey combination.
    /// Other keys that are also down do not prevent the match, as in VMware Workstation.
    /// </summary>
    /// <param name="pressed">The modifier keys that are down.</param>
    /// <param name="hotkey">The hotkey combination.</param>
    /// <returns>True when the hotkey modifiers are down.</returns>
    public static bool Matches(HotkeyModifiers pressed, HotkeyModifiers hotkey) =>
        hotkey != HotkeyModifiers.None && (pressed & hotkey) == hotkey;

    /// <summary>
    /// Gives all the keyboard shortcuts of the application for a hotkey combination.
    /// </summary>
    /// <param name="modifiers">The hotkey modifiers.</param>
    /// <returns>The shortcuts. The hotkeys come first.</returns>
    public static IReadOnlyList<KeyboardShortcut> Shortcuts(HotkeyModifiers modifiers)
    {
        var list = new List<KeyboardShortcut>(FixedShortcuts.Length + 2)
        {
            new("Enter or exit full screen", FullScreenText(modifiers)),
            new("Exit full screen", "Esc"),
        };
        list.AddRange(FixedShortcuts);
        return list;
    }
}
