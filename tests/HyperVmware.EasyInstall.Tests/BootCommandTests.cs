using HyperVmware.EasyInstall.BootCommands;

namespace HyperVmware.EasyInstall.Tests;

/// <summary>
/// Tests for <see cref="BootCommand"/>.
/// </summary>
public class BootCommandTests
{
    /// <summary>
    /// Checks that text, keys and waits become separate steps.
    /// </summary>
    [Fact]
    public void ParsesTokens()
    {
        BootCommand command = BootCommand.Parse("<wait10>c<wait2>linux /casper/vmlinuz ---<enter><up><F10><wait>");

        Assert.Collection(
            command.Steps,
            s => Assert.Equal(TimeSpan.FromSeconds(10), s.Delay),
            s => Assert.Equal("c", s.Text),
            s => Assert.Equal(TimeSpan.FromSeconds(2), s.Delay),
            s => Assert.Equal("linux /casper/vmlinuz ---", s.Text),
            s => Assert.Equal((ushort)0x0D, s.VirtualKey),
            s => Assert.Equal((ushort)0x26, s.VirtualKey),
            s => Assert.Equal((ushort)0x79, s.VirtualKey),
            s => Assert.Equal(TimeSpan.FromSeconds(1), s.Delay));
        Assert.Equal(TimeSpan.FromSeconds(13), command.TotalWait);
    }

    /// <summary>
    /// Checks that a "&lt;" that does not start a known token is text.
    /// </summary>
    [Fact]
    public void UnknownTokensAreText()
    {
        BootCommand command = BootCommand.Parse("a<b>c<waitx><");
        BootStep step = Assert.Single(command.Steps);
        Assert.Equal("a<b>c<waitx><", step.Text);
    }

    /// <summary>
    /// Checks that characters that the keyboard cannot type are refused.
    /// </summary>
    [Fact]
    public void RefusesNonAscii()
    {
        Assert.Throws<ArgumentException>(() => BootCommand.Parse("é"));
        Assert.Throws<ArgumentException>(() => BootCommand.Parse("a\nb"));
        Assert.True(BootCommand.Parse(string.Empty).IsEmpty);
    }
}
