namespace HyperVmware.Displays;

/// <summary>
/// How the console shows a guest display that does not have the size of the console area. The two stretch modes are
/// the "Stretch Guest" modes of VMware Workstation. No mode changes the guest resolution.
/// </summary>
public enum DisplayScaleMode
{
    /// <summary>The largest picture that fits the area and keeps the shape of the guest display.</summary>
    KeepAspectRatio,

    /// <summary>The picture fills the area. The shape of the guest display can change.</summary>
    FreeStretch,

    /// <summary>One guest pixel uses one host pixel.</summary>
    RealSize,
}

/// <summary>
/// Calculates the position of a guest display in the console area.
/// </summary>
public static class DisplayScaling
{
    /// <summary>
    /// Gives the rectangle for the picture of the guest display. The picture is in the center of the area.
    /// </summary>
    /// <param name="mode">The scale mode.</param>
    /// <param name="guestWidth">The width of the guest display in pixels, or 0 when it is not known.</param>
    /// <param name="guestHeight">The height of the guest display in pixels, or 0 when it is not known.</param>
    /// <param name="areaWidth">The width of the console area in pixels.</param>
    /// <param name="areaHeight">The height of the console area in pixels.</param>
    /// <returns>
    /// The rectangle, relative to the area. It is the full area for an unknown guest size, and for
    /// a real-size display that is larger than the area: the view then needs the full area for its scroll bars.
    /// </returns>
    public static DisplayRect Place(DisplayScaleMode mode, int guestWidth, int guestHeight, int areaWidth, int areaHeight)
    {
        var area = new DisplayRect(0, 0, Math.Max(0, areaWidth), Math.Max(0, areaHeight));
        if (mode == DisplayScaleMode.FreeStretch || guestWidth <= 0 || guestHeight <= 0 || area.IsEmpty)
        {
            return area;
        }

        if (mode == DisplayScaleMode.RealSize)
        {
            return guestWidth <= area.Width && guestHeight <= area.Height ? Center(guestWidth, guestHeight, area) : area;
        }

        // Compare the aspect ratios with whole numbers. The side that touches the edges gets the exact size of the area.
        bool fillsWidth = (long)guestWidth * area.Height >= (long)guestHeight * area.Width;
        return fillsWidth
            ? Center(area.Width, Scale(guestHeight, area.Width, guestWidth), area)
            : Center(Scale(guestWidth, area.Height, guestHeight), area.Height, area);
    }

    /// <summary>
    /// Multiplies a length by a ratio and rounds the result to the nearest pixel.
    /// </summary>
    /// <param name="length">The length in pixels.</param>
    /// <param name="numerator">The numerator of the ratio.</param>
    /// <param name="denominator">The denominator of the ratio.</param>
    /// <returns>The new length, at least 1.</returns>
    private static int Scale(int length, int numerator, int denominator)
        => (int)Math.Max(1, (((long)length * numerator) + (denominator / 2)) / denominator);

    /// <summary>
    /// Puts a size in the center of an area.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="area">The area.</param>
    /// <returns>The rectangle.</returns>
    private static DisplayRect Center(int width, int height, DisplayRect area)
        => new((area.Width - width) / 2, (area.Height - height) / 2, width, height);
}
