using System.Globalization;
using HyperVmware.Performance;
using Xunit;

namespace HyperVmware.Performance.Tests;

/// <summary>
/// Tests for the text formats, the graph scales and the file names.
/// </summary>
public class FormatTests
{
    /// <summary>
    /// Sets the invariant culture, so that the decimal separator is a dot on all computers.
    /// </summary>
    public FormatTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    }

    /// <summary>
    /// Makes sure that data rates use the correct unit and precision.
    /// </summary>
    /// <param name="value">The rate in bytes for each second.</param>
    /// <param name="expected">The expected text.</param>
    [Theory]
    [InlineData(0, "0 B/s")]
    [InlineData(-3, "0 B/s")]
    [InlineData(double.NaN, "0 B/s")]
    [InlineData(512, "512 B/s")]
    [InlineData(1536, "1.5 KB/s")]
    [InlineData(150 * 1024, "150 KB/s")]
    [InlineData(4.5 * 1024 * 1024, "4.5 MB/s")]
    [InlineData(3.0 * 1024 * 1024 * 1024 * 1024, "3072 GB/s")]
    public void Rate(double value, string expected) => Assert.Equal(expected, PerformanceFormat.Rate(value));

    /// <summary>
    /// Makes sure that memory sizes change to gigabytes from 1024 MB.
    /// </summary>
    /// <param name="value">The size in megabytes.</param>
    /// <param name="expected">The expected text.</param>
    [Theory]
    [InlineData(512, "512 MB")]
    [InlineData(1023.6, "1024 MB")]
    [InlineData(1024, "1 GB")]
    [InlineData(3584, "3.5 GB")]
    public void Memory(double value, string expected) => Assert.Equal(expected, PerformanceFormat.Memory(value));

    /// <summary>
    /// Makes sure that percent values are limited to 0 through 100.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="expected">The expected text.</param>
    [Theory]
    [InlineData(37.4, "37%")]
    [InlineData(150, "100%")]
    [InlineData(-1, "0%")]
    public void Percent(double value, string expected) => Assert.Equal(expected, PerformanceFormat.Percent(value));

    /// <summary>
    /// Makes sure that the top of a scale is the next value of the series 1, 2, 5, 10, and not less than the floor.
    /// </summary>
    /// <param name="max">The largest value.</param>
    /// <param name="floor">The smallest top.</param>
    /// <param name="expected">The expected top.</param>
    [Theory]
    [InlineData(0, 10, 10)]
    [InlineData(7, 10, 10)]
    [InlineData(11, 10, 20)]
    [InlineData(20, 10, 20)]
    [InlineData(21, 10, 50)]
    [InlineData(51, 10, 100)]
    [InlineData(0.3, 0.1, 0.5)]
    [InlineData(double.NaN, 64, 100)]
    public void NiceCeiling(double max, double floor, double expected) =>
        Assert.Equal(expected, PerformanceFormat.NiceCeiling(max, floor), 9);

    /// <summary>
    /// Makes sure that a capture file name has the name and the time, and no characters that Windows refuses.
    /// </summary>
    [Fact]
    public void CaptureFileName()
    {
        var time = new DateTime(2026, 12, 18, 14, 5, 9);
        Assert.Equal("Web 01 2026-12-18 14-05-09.png", ScreenCaptureNames.FileName("Web 01", time));
        Assert.Equal("a_b_c_ 2026-12-18 14-05-09.png", ScreenCaptureNames.FileName("a/b:c?", time));
        Assert.Equal("Virtual machine 2026-12-18 14-05-09.png", ScreenCaptureNames.FileName(" .. ", time));
    }
}
