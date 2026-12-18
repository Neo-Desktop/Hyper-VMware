namespace HyperVmware.Preferences.Tests;

/// <summary>
/// Tests for <see cref="Hotkeys"/> and <see cref="TrayPolicy"/>.
/// </summary>
public sealed class HotkeysTests
{
    private const HotkeyModifiers CtrlAlt = HotkeyModifiers.Control | HotkeyModifiers.Alt;
    private const HotkeyModifiers CtrlShiftAlt = HotkeyModifiers.Control | HotkeyModifiers.Shift | HotkeyModifiers.Alt;

    /// <summary>The text uses the Windows order: Ctrl, Shift, Alt, Win.</summary>
    [Theory]
    [InlineData(CtrlAlt, "Ctrl+Alt")]
    [InlineData(CtrlShiftAlt, "Ctrl+Shift+Alt")]
    [InlineData(HotkeyModifiers.Control | HotkeyModifiers.Windows, "Ctrl+Win")]
    [InlineData(HotkeyModifiers.None, "")]
    public void TextUsesWindowsOrder(HotkeyModifiers modifiers, string expected) => Assert.Equal(expected, Hotkeys.ToText(modifiers));

    /// <summary>A combination must have Ctrl and one other modifier key.</summary>
    [Theory]
    [InlineData(CtrlAlt, true)]
    [InlineData(CtrlShiftAlt, true)]
    [InlineData(HotkeyModifiers.Control | HotkeyModifiers.Shift, true)]
    [InlineData(HotkeyModifiers.Control, false)]
    [InlineData(HotkeyModifiers.Alt | HotkeyModifiers.Shift, false)]
    [InlineData(HotkeyModifiers.None, false)]
    [InlineData((HotkeyModifiers)0x12, false)]
    public void ValidityNeedsCtrlAndAnotherKey(HotkeyModifiers modifiers, bool expected) => Assert.Equal(expected, Hotkeys.IsValid(modifiers));

    /// <summary>All presets are valid and different.</summary>
    [Fact]
    public void PresetsAreValidAndDistinct()
    {
        Assert.All(Hotkeys.Presets, p => Assert.True(Hotkeys.IsValid(p)));
        Assert.Equal(Hotkeys.Presets.Count, Hotkeys.Presets.Distinct().Count());
        Assert.Equal(AppPreferences.DefaultHotkeyModifiers, Hotkeys.Presets[0]);
    }

    /// <summary>Extra modifier keys do not prevent a match. A missing modifier key does.</summary>
    [Fact]
    public void MatchesNeedsAllHotkeyModifiers()
    {
        Assert.True(Hotkeys.Matches(CtrlAlt, CtrlAlt));
        Assert.True(Hotkeys.Matches(CtrlShiftAlt, CtrlAlt));
        Assert.False(Hotkeys.Matches(CtrlAlt, CtrlShiftAlt));
        Assert.False(Hotkeys.Matches(CtrlAlt, HotkeyModifiers.None));
    }

    /// <summary>The shortcut list starts with the full screen hotkey of the selected combination.</summary>
    [Fact]
    public void ShortcutsStartWithFullScreen()
    {
        IReadOnlyList<KeyboardShortcut> list = Hotkeys.Shortcuts(CtrlShiftAlt);

        Assert.Equal("Ctrl+Shift+Alt+Enter", list[0].Gesture);
        Assert.Contains(list, s => s.Gesture == "Ctrl+P");
        Assert.Equal(list.Count, list.Select(s => s.Action).Distinct().Count());
    }

    /// <summary>The icon rules for each icon mode.</summary>
    [Theory]
    [InlineData(TrayIconMode.Always, false, false, true)]
    [InlineData(TrayIconMode.WhenVmsRunning, false, false, false)]
    [InlineData(TrayIconMode.WhenVmsRunning, true, false, true)]
    [InlineData(TrayIconMode.Never, true, false, false)]
    [InlineData(TrayIconMode.Never, false, true, true)]
    public void ShowIconFollowsMode(TrayIconMode mode, bool running, bool hidden, bool expected) =>
        Assert.Equal(expected, TrayPolicy.ShowIcon(new AppPreferences { TrayIcon = mode }, running, hidden));

    /// <summary>The window hides on close only when the background preference is on and the icon can show.</summary>
    [Theory]
    [InlineData(true, TrayIconMode.Always, false, true)]
    [InlineData(false, TrayIconMode.Always, true, false)]
    [InlineData(true, TrayIconMode.WhenVmsRunning, false, false)]
    [InlineData(true, TrayIconMode.WhenVmsRunning, true, true)]
    [InlineData(true, TrayIconMode.Never, true, false)]
    public void HideOnCloseNeedsBackgroundAndIcon(bool background, TrayIconMode mode, bool running, bool expected) =>
        Assert.Equal(expected, TrayPolicy.HideOnClose(new AppPreferences { KeepRunningInBackground = background, TrayIcon = mode }, running));
}
