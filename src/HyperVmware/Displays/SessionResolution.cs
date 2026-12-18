using System.Globalization;

namespace HyperVmware.Displays;

/// <summary>
/// The display resolution of an enhanced session, in pixels. The Remote Desktop display control protocol
/// (MS-RDPEDISP) accepts a width and a height from 200 to 8192 pixels, and the width must be an even number.
/// </summary>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
public readonly record struct SessionResolution(int Width, int Height)
{
    /// <summary>The smallest width or height that the protocol accepts.</summary>
    public const int Minimum = 200;

    /// <summary>The largest width or height that the protocol accepts.</summary>
    public const int Maximum = 8192;

    /// <summary>
    /// The resolutions that the connection settings offer, as the slider of Virtual Machine Connection does.
    /// </summary>
    public static IReadOnlyList<SessionResolution> Presets { get; } =
    [
        new(1024, 768),
        new(1280, 720),
        new(1280, 800),
        new(1280, 1024),
        new(1366, 768),
        new(1440, 900),
        new(1600, 900),
        new(1680, 1050),
        new(1920, 1080),
        new(1920, 1200),
        new(2560, 1440),
        new(2560, 1600),
        new(3840, 2160),
    ];

    /// <summary>
    /// Gives the resolution that fills an area. The size changes to the limits of the protocol, and the width
    /// changes to an even number.
    /// </summary>
    /// <param name="width">The width of the area in pixels.</param>
    /// <param name="height">The height of the area in pixels.</param>
    /// <returns>The resolution, or null when the area is smaller than <see cref="Minimum"/> in one direction.</returns>
    public static SessionResolution? Fit(double width, double height)
    {
        if (double.IsNaN(width) || double.IsNaN(height) || width < Minimum || height < Minimum)
        {
            return null;
        }

        int w = (int)Math.Min(width, Maximum) & ~1;
        int h = (int)Math.Min(height, Maximum);
        return new SessionResolution(w, h);
    }

    /// <summary>
    /// Reads a resolution in the form "1920x1080".
    /// </summary>
    /// <param name="text">The text. Null or empty gives false.</param>
    /// <param name="resolution">The resolution, when the method gives true.</param>
    /// <returns>True when the text is a resolution inside the limits of the protocol.</returns>
    public static bool TryParse(string? text, out SessionResolution resolution)
    {
        resolution = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        ReadOnlySpan<char> span = text.AsSpan().Trim();
        int x = span.IndexOfAny('x', 'X');
        if (x <= 0
            || !int.TryParse(span[..x], NumberStyles.None, CultureInfo.InvariantCulture, out int w)
            || !int.TryParse(span[(x + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out int h)
            || w < Minimum || w > Maximum || h < Minimum || h > Maximum || (w & 1) != 0)
        {
            return false;
        }

        resolution = new SessionResolution(w, h);
        return true;
    }

    /// <summary>Gives the resolution in the form "1920x1080".</summary>
    /// <returns>The text.</returns>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Width}x{Height}");
}
