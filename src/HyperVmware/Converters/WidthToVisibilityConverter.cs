using System.Globalization;
using System.Windows;

namespace HyperVmware.Converters;

/// <summary>
/// Changes a width to <see cref="Visibility.Visible"/> when it is at least the width in the converter parameter,
/// and to <see cref="Visibility.Collapsed"/> when it is less. A toolbar uses it to hide the button labels, and keep the icons,
/// when the window is narrow. The buttons keep their tooltips.
/// </summary>
public sealed class WidthToVisibilityConverter : OneWayConverter
{
    /// <summary>
    /// Gives the visibility for a width.
    /// </summary>
    /// <param name="value">The width (a double). A width of 0 or less, as before the first layout, gives Visible.</param>
    /// <param name="targetType">Not used.</param>
    /// <param name="parameter">The smallest width that shows the element, as a number or a text in invariant format.</param>
    /// <param name="culture">Not used.</param>
    /// <returns>Visible or Collapsed.</returns>
    public override object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => IsVisible(value as double? ?? 0, ReadLimit(parameter)) ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// Gives true when an element shows at a width.
    /// </summary>
    /// <param name="width">The width. A width of 0 or less, as before the first layout, shows the element.</param>
    /// <param name="limit">The smallest width that shows the element.</param>
    /// <returns>True when the element shows.</returns>
    public static bool IsVisible(double width, double limit) => width <= 0 || width >= limit;

    /// <summary>
    /// Reads the converter parameter.
    /// </summary>
    /// <param name="parameter">A number, or a text in invariant format.</param>
    /// <returns>The width, or 0 when the parameter is not a number.</returns>
    private static double ReadLimit(object? parameter) => parameter switch
    {
        double d => d,
        int i => i,
        string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) => d,
        _ => 0,
    };
}
