using HyperVmware.Services;
using Xunit;

namespace HyperVmware.Display.Tests;

/// <summary>
/// Tests for the keyboard input of the console: <see cref="GuestKeyboardText"/> (Type Clipboard Text)
/// and <see cref="GuestKeyCombo"/> (Send Key).
/// </summary>
public sealed class GuestKeyboardTests
{
    /// <summary>
    /// Each kind of line break gives one Enter key, and a tab gives one Tab key.
    /// </summary>
    [Fact]
    public void LineBreaksAndTabsBecomeKeys()
    {
        GuestKeyboardText plan = GuestKeyboardText.Plan("a\r\nb\nc\rd\te");

        Assert.Equal(
            new[]
            {
                TypedTextStep.Chars("a"),
                TypedTextStep.Key(GuestKeyboardText.EnterKey),
                TypedTextStep.Chars("b"),
                TypedTextStep.Key(GuestKeyboardText.EnterKey),
                TypedTextStep.Chars("c"),
                TypedTextStep.Key(GuestKeyboardText.EnterKey),
                TypedTextStep.Chars("d"),
                TypedTextStep.Key(GuestKeyboardText.TabKey),
                TypedTextStep.Chars("e"),
            },
            plan.Steps);
        Assert.Equal(9, plan.TypedCount);
        Assert.Equal(0, plan.SkippedCount);
    }

    /// <summary>
    /// Two line breaks in a row give two Enter keys: an empty line stays.
    /// </summary>
    [Fact]
    public void EmptyLinesStay()
    {
        GuestKeyboardText plan = GuestKeyboardText.Plan("\r\n\r\n");
        Assert.Equal(2, plan.Steps.Count);
        Assert.All(plan.Steps, s => Assert.True(s.IsKey));
    }

    /// <summary>
    /// Typographic characters change to ASCII, and the keyboard skips other characters. A surrogate pair counts one time.
    /// </summary>
    [Fact]
    public void NonAsciiIsChangedOrSkipped()
    {
        GuestKeyboardText plan = GuestKeyboardText.Plan("\u201CHi\u201D \u2014 it\u2019s caf\u00E9 \uD83D\uDE00\u0007");

        Assert.Equal(new[] { TypedTextStep.Chars("\"Hi\" - it's caf ") }, plan.Steps);
        Assert.Equal(3, plan.SkippedCount);
    }

    /// <summary>
    /// A long text goes into steps of at most the chunk length, with no character lost.
    /// </summary>
    [Fact]
    public void LongTextIsChunked()
    {
        string text = new('x', 1000);
        GuestKeyboardText plan = GuestKeyboardText.Plan(text, chunkLength: 256);

        Assert.Equal(new[] { 256, 256, 256, 232 }, plan.Steps.Select(s => s.Text!.Length));
        Assert.Equal(text, string.Concat(plan.Steps.Select(s => s.Text)));
        Assert.Equal(1000, plan.TypedCount);
    }

    /// <summary>
    /// An empty or null text gives no steps, and a chunk length below 1 is refused.
    /// </summary>
    [Fact]
    public void EmptyTextAndBadChunk()
    {
        Assert.True(GuestKeyboardText.Plan(null).IsEmpty);
        Assert.True(GuestKeyboardText.Plan(string.Empty).IsEmpty);
        Assert.True(GuestKeyboardText.Plan("\u00E9").IsEmpty);
        Assert.Throws<ArgumentOutOfRangeException>(() => GuestKeyboardText.Plan("a", 0));
    }

    /// <summary>
    /// Ctrl+Alt+F1 pushes Ctrl, Alt and F1, then releases them in the opposite order.
    /// </summary>
    [Fact]
    public void ComboReleasesInOppositeOrder()
    {
        GuestKeyCombo f1 = GuestKeyCombo.All.Single(c => c.Name == "Ctrl+Alt+F1");
        Assert.Equal(new byte[] { 0x1D, 0x38, 0x3B, 0xBB, 0xB8, 0x9D }, f1.ToScancodes());

        GuestKeyCombo f12 = GuestKeyCombo.All.Single(c => c.Name == "Ctrl+Alt+F12");
        Assert.Equal(new byte[] { 0x1D, 0x38, 0x58, 0xD8, 0xB8, 0x9D }, f12.ToScancodes());
    }

    /// <summary>
    /// An extended key has the 0xE0 prefix on its push and on its release.
    /// </summary>
    [Fact]
    public void ExtendedKeysHavePrefix()
    {
        GuestKeyCombo del = GuestKeyCombo.All.Single(c => c.Name == "Ctrl+Alt+Del");
        Assert.Equal(new byte[] { 0x1D, 0x38, 0xE0, 0x53, 0xE0, 0xD3, 0xB8, 0x9D }, del.ToScancodes());

        GuestKeyCombo print = GuestKeyCombo.All.Single(c => c.Name == "Print Screen");
        Assert.Equal(new byte[] { 0xE0, 0x37, 0xE0, 0xB7 }, print.ToScancodes());
    }

    /// <summary>
    /// The menu has F1 to F12 for the Linux virtual terminals, and Ctrl+Alt+Backspace, with unique names.
    /// </summary>
    [Fact]
    public void MenuHasTheExpectedCombos()
    {
        string[] names = GuestKeyCombo.All.Select(c => c.Name).ToArray();
        for (int f = 1; f <= 12; f++)
        {
            Assert.Contains($"Ctrl+Alt+F{f}", names);
        }

        Assert.Contains("Ctrl+Alt+Backspace", names);
        Assert.Equal(names.Length, names.Distinct().Count());
    }
}
