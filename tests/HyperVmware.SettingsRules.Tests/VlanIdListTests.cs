using HyperVmware.SettingsRules;
using Xunit;

namespace HyperVmware.SettingsRules.Tests;

/// <summary>
/// Tests the read and write of VLAN lists in <see cref="VlanIdList"/>.
/// </summary>
public class VlanIdListTests
{
    /// <summary>
    /// Single identifiers and ranges are read, sorted and without duplicates.
    /// </summary>
    [Fact]
    public void ParsesItemsAndRanges()
    {
        Assert.Null(VlanIdList.TryParse(" 30-33, 10;20 10  31 ", out ushort[] ids));
        Assert.Equal(new ushort[] { 10, 20, 30, 31, 32, 33 }, ids);
    }

    /// <summary>
    /// An empty text is an empty list.
    /// </summary>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyTextIsEmptyList(string? text)
    {
        Assert.Null(VlanIdList.TryParse(text, out ushort[] ids));
        Assert.Empty(ids);
    }

    /// <summary>
    /// Identifiers out of the range, words, reversed ranges and negative numbers are refused.
    /// </summary>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData("0")]
    [InlineData("4095")]
    [InlineData("10,abc")]
    [InlineData("40-30")]
    [InlineData("-5")]
    [InlineData("10-")]
    [InlineData("1-2-3")]
    public void BadTextIsRefused(string text)
    {
        Assert.NotNull(VlanIdList.TryParse(text, out ushort[] ids));
        Assert.Empty(ids);
    }

    /// <summary>
    /// The full range has all 4094 identifiers.
    /// </summary>
    [Fact]
    public void FullRangeHasAllIdentifiers()
    {
        Assert.Null(VlanIdList.TryParse("1-4094", out ushort[] ids));
        Assert.Equal(4094, ids.Length);
        Assert.Equal(1, ids[0]);
        Assert.Equal(4094, ids[^1]);
    }

    /// <summary>
    /// Three or more identifiers in sequence become a range. Two identifiers in sequence stay separate.
    /// </summary>
    [Fact]
    public void FormatMakesRanges()
    {
        Assert.Equal("10,11,20-23,40", VlanIdList.Format(new ushort[] { 40, 23, 22, 21, 20, 11, 10, 10 }));
        Assert.Equal(string.Empty, VlanIdList.Format(null));
        Assert.Equal(string.Empty, VlanIdList.Format(new ushort[] { 0, 4095 }));
    }

    /// <summary>
    /// Normalize gives the same text for the same identifiers, and keeps a bad text so that the page can show the error.
    /// </summary>
    [Fact]
    public void NormalizeGivesOneForm()
    {
        Assert.Equal("1-3,7", VlanIdList.Normalize("3, 2,1 ,7"));
        Assert.Equal(VlanIdList.Normalize("1-3,7"), VlanIdList.Normalize("7,1,2,3"));
        Assert.Equal("abc", VlanIdList.Normalize(" abc "));
    }

    /// <summary>
    /// A text that Format writes gives the same identifiers when it is read again.
    /// </summary>
    [Fact]
    public void FormatAndParseRoundTrip()
    {
        var random = new Random(42);
        ushort[] input = Enumerable.Range(0, 500).Select(_ => (ushort)random.Next(1, 4095)).ToArray();
        Assert.Null(VlanIdList.TryParse(VlanIdList.Format(input), out ushort[] ids));
        Assert.Equal(input.Distinct().Order().ToArray(), ids);
    }
}
