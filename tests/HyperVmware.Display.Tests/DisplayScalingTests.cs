using HyperVmware.Displays;
using Xunit;

namespace HyperVmware.Display.Tests;

/// <summary>
/// Tests for <see cref="DisplayScaling"/>.
/// </summary>
public sealed class DisplayScalingTests
{
    /// <summary>
    /// Each mode gives the correct rectangle for guests that are smaller and larger than the area.
    /// </summary>
    /// <param name="mode">The scale mode.</param>
    /// <param name="guestWidth">The guest width.</param>
    /// <param name="guestHeight">The guest height.</param>
    /// <param name="areaWidth">The area width.</param>
    /// <param name="areaHeight">The area height.</param>
    /// <param name="x">The expected left edge.</param>
    /// <param name="y">The expected top edge.</param>
    /// <param name="width">The expected width.</param>
    /// <param name="height">The expected height.</param>
    [Theory]
    // A 4:3 guest on a 16:9 monitor gets bars at the left and right.
    [InlineData(DisplayScaleMode.KeepAspectRatio, 640, 480, 1920, 1080, 240, 0, 1440, 1080)]
    // A 16:9 guest on a 4:3 monitor gets bars at the top and bottom.
    [InlineData(DisplayScaleMode.KeepAspectRatio, 800, 450, 1024, 768, 0, 96, 1024, 576)]
    // A larger guest becomes smaller.
    [InlineData(DisplayScaleMode.KeepAspectRatio, 3840, 2160, 1000, 1000, 0, 218, 1000, 563)]
    // The same aspect ratio fills the area.
    [InlineData(DisplayScaleMode.KeepAspectRatio, 1280, 720, 3840, 2160, 0, 0, 3840, 2160)]
    [InlineData(DisplayScaleMode.FreeStretch, 640, 480, 1920, 1080, 0, 0, 1920, 1080)]
    [InlineData(DisplayScaleMode.RealSize, 640, 480, 1920, 1080, 640, 300, 640, 480)]
    // A real-size guest that is too large in one direction gets the full area, for the scroll bars.
    [InlineData(DisplayScaleMode.RealSize, 640, 1200, 1920, 1080, 0, 0, 1920, 1080)]
    public void PlacesTheGuest(DisplayScaleMode mode, int guestWidth, int guestHeight, int areaWidth, int areaHeight, int x, int y, int width, int height)
        => Assert.Equal(new DisplayRect(x, y, width, height), DisplayScaling.Place(mode, guestWidth, guestHeight, areaWidth, areaHeight));

    /// <summary>
    /// An unknown guest size gives the full area. A collapsed area gives an empty rectangle and no error.
    /// </summary>
    /// <param name="mode">The scale mode.</param>
    [Theory]
    [InlineData(DisplayScaleMode.KeepAspectRatio)]
    [InlineData(DisplayScaleMode.FreeStretch)]
    [InlineData(DisplayScaleMode.RealSize)]
    public void AcceptsUnknownGuestAndEmptyArea(DisplayScaleMode mode)
    {
        Assert.Equal(new DisplayRect(0, 0, 800, 600), DisplayScaling.Place(mode, 0, 0, 800, 600));
        Assert.True(DisplayScaling.Place(mode, 640, 480, 0, 600).IsEmpty);
        Assert.True(DisplayScaling.Place(mode, 640, 480, -5, -5).IsEmpty);
    }

    /// <summary>
    /// For many sizes, the picture stays in the area, touches two opposite edges and has an aspect ratio error of less than one pixel.
    /// </summary>
    [Fact]
    public void KeepAspectRatioFitsEachSize()
    {
        var random = new Random(1);
        for (int i = 0; i < 100_000; i++)
        {
            int gw = random.Next(200, 8193), gh = random.Next(200, 8193), aw = random.Next(50, 8193), ah = random.Next(50, 8193);
            DisplayRect r = DisplayScaling.Place(DisplayScaleMode.KeepAspectRatio, gw, gh, aw, ah);

            Assert.True(r.X >= 0 && r.Y >= 0 && r.Right <= aw && r.Bottom <= ah);
            Assert.True(r.Width == aw || r.Height == ah);
            double error = r.Width == aw ? r.Height - ((double)gh * aw / gw) : r.Width - ((double)gw * ah / gh);
            Assert.InRange(error, -1, 1);
        }
    }

    /// <summary>
    /// The settings keep the scale mode by its name. Settings from an older version keep the aspect ratio.
    /// </summary>
    [Fact]
    public void StoreKeepsScaleMode()
    {
        string root = Path.Combine(Path.GetTempPath(), "hvm-scale-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new VmDisplaySettingsStore(root);
            Assert.True(store.Save("hv01", "vm", new VmDisplaySettings { ScaleMode = DisplayScaleMode.FreeStretch }));

            Assert.Equal(DisplayScaleMode.FreeStretch, store.Load("hv01", "vm").ScaleMode);
            Assert.Contains("FreeStretch", File.ReadAllText(Directory.GetFiles(root, "*.json", SearchOption.AllDirectories).Single()));
            Assert.Equal(DisplayScaleMode.KeepAspectRatio, store.Load("hv01", "other").ScaleMode);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
