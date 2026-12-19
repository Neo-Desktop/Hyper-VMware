using System.Globalization;
using HyperVmware.Metering;
using Xunit;

namespace HyperVmware.Metering.Tests;

/// <summary>
/// Tests of <see cref="MeteringFormat"/>.
/// </summary>
public sealed class MeteringFormatTests
{
    /// <summary>Uses a fixed culture, so that the decimal point is a dot.</summary>
    public MeteringFormatTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    }

    /// <summary>The processor speed uses MHz below 1000 and GHz above.</summary>
    [Fact]
    public void MhzText()
    {
        Assert.Equal("850 MHz", MeteringFormat.Mhz(850.2));
        Assert.Equal("2.4 GHz", MeteringFormat.Mhz(2400));
        Assert.Equal(MeteringFormat.NoValue, MeteringFormat.Mhz(null));
    }

    /// <summary>The sizes use MB and GB.</summary>
    [Fact]
    public void MegabytesText()
    {
        Assert.Equal("512 MB", MeteringFormat.Megabytes(512));
        Assert.Equal("3.5 GB", MeteringFormat.Megabytes(3584));
        Assert.Equal(MeteringFormat.NoValue, MeteringFormat.Megabytes(null));
    }

    /// <summary>The duration uses the two largest units.</summary>
    [Theory]
    [InlineData(0, 0, 0, 30, "less than 1 minute")]
    [InlineData(0, 0, 1, 0, "1 minute")]
    [InlineData(0, 2, 5, 0, "2 hours 5 minutes")]
    [InlineData(0, 1, 0, 0, "1 hour")]
    [InlineData(3, 4, 59, 0, "3 days 4 hours")]
    [InlineData(1, 0, 10, 0, "1 day")]
    public void DurationText(int days, int hours, int minutes, int seconds, string expected) =>
        Assert.Equal(expected, MeteringFormat.Duration(new TimeSpan(days, hours, minutes, seconds)));

    /// <summary>A report gives ten rows, with the network totals.</summary>
    [Fact]
    public void RowsHaveAllValues()
    {
        var report = new VmMeteringReport
        {
            VmId = "x",
            Enabled = true,
            AverageCpuMhz = 100,
            Network = new[] { new MeteredTraffic("0.0.0.0/0", 10, 20) },
        };

        IReadOnlyList<KeyValuePair<string, string>> rows = MeteringFormat.Rows(report);

        Assert.Equal(10, rows.Count);
        Assert.Equal("100 MHz", rows[0].Value);
        Assert.Equal("10 MB", rows[8].Value);
        Assert.Equal("20 MB", rows[9].Value);
        Assert.Equal(MeteringFormat.NoValue, rows[1].Value);
    }
}
