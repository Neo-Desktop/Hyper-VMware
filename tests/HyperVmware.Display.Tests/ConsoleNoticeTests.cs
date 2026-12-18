using HyperVmware.Displays;
using Xunit;

namespace HyperVmware.Display.Tests;

/// <summary>
/// Tests for <see cref="ConsoleNoticeList"/>, the message boxes at the bottom right of the console.
/// </summary>
public sealed class ConsoleNoticeTests
{
    private static readonly DateTime Start = new(2026, 12, 18, 9, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// The newest message is first. The same text again moves to the start with the new severity, and is not a second box.
    /// </summary>
    [Fact]
    public void NewestFirstWithoutDuplicates()
    {
        var list = new ConsoleNoticeList();
        list.Show("a", NoticeSeverity.Info, Start);
        list.Show("b", NoticeSeverity.Warning, Start);
        list.Show(" a ", NoticeSeverity.Error, Start);

        Assert.Equal(new[] { "a", "b" }, list.Select(n => n.Text));
        Assert.Equal(NoticeSeverity.Error, list[0].Severity);
        Assert.Null(list[0].ExpiresAt);
    }

    /// <summary>
    /// The list keeps at most three boxes: the oldest goes away.
    /// </summary>
    [Fact]
    public void KeepsAtMostThree()
    {
        var list = new ConsoleNoticeList();
        foreach (string text in new[] { "1", "2", "3", "4" })
        {
            list.Show(text, NoticeSeverity.Warning, Start);
        }

        Assert.Equal(new[] { "4", "3", "2" }, list.Select(n => n.Text));
    }

    /// <summary>
    /// An empty text adds no box.
    /// </summary>
    [Fact]
    public void EmptyTextAddsNothing()
    {
        var list = new ConsoleNoticeList();
        Assert.Null(list.Show(null, NoticeSeverity.Error, Start));
        Assert.Null(list.Show("  ", NoticeSeverity.Error, Start));
        Assert.Empty(list);
    }

    /// <summary>
    /// Only information boxes close by themselves, after their lifetime. Warnings and errors stay.
    /// </summary>
    [Fact]
    public void OnlyInformationExpires()
    {
        var list = new ConsoleNoticeList();
        list.Show("info", NoticeSeverity.Info, Start);
        list.Show("warn", NoticeSeverity.Warning, Start);
        list.Show("err", NoticeSeverity.Error, Start);

        Assert.False(list.RemoveExpired(Start + ConsoleNoticeList.InfoLifetime - TimeSpan.FromMilliseconds(1)));
        Assert.Equal(3, list.Count);

        Assert.True(list.RemoveExpired(Start + ConsoleNoticeList.InfoLifetime));
        Assert.Equal(new[] { "err", "warn" }, list.Select(n => n.Text));
        Assert.False(list.RemoveExpired(Start + TimeSpan.FromDays(1)));
    }

    /// <summary>
    /// RemoveAll removes one severity only, for example the errors after a new connection.
    /// </summary>
    [Fact]
    public void RemoveAllKeepsOtherSeverities()
    {
        var list = new ConsoleNoticeList();
        list.Show("err1", NoticeSeverity.Error, Start);
        list.Show("warn", NoticeSeverity.Warning, Start);
        list.Show("err2", NoticeSeverity.Error, Start);

        list.RemoveAll(NoticeSeverity.Error);
        Assert.Equal(new[] { "warn" }, list.Select(n => n.Text));
    }

    /// <summary>
    /// Each severity has its own icon.
    /// </summary>
    [Fact]
    public void EachSeverityHasAnIcon()
    {
        string[] glyphs = Enum.GetValues<NoticeSeverity>().Select(s => new ConsoleNotice("x", s, null).Glyph).ToArray();
        Assert.Equal(glyphs.Length, glyphs.Distinct().Count());
    }
}
