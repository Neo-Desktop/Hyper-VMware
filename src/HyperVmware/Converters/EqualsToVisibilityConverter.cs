using System.Globalization;
using System.Windows;

namespace HyperVmware.Converters;

/// <summary>
/// Changes a value to <see cref="Visibility.Visible"/> when its text is the same as the converter parameter,
/// and to <see cref="Visibility.Collapsed"/> when it is not. A wizard uses it to show the page with
/// the current page number, for example ConverterParameter=1.
/// </summary>
public sealed class EqualsToVisibilityConverter : OneWayConverter
{
    /// <summary>
    /// Compares the value and the parameter as invariant text.
    /// </summary>
    /// <param name="value">The value, for example the current page number.</param>
    /// <param name="targetType">Not used.</param>
    /// <param name="parameter">The value that makes the element visible.</param>
    /// <param name="culture">Not used.</param>
    /// <returns>Visible or Collapsed.</returns>
    public override object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.Equals(
            System.Convert.ToString(value, CultureInfo.InvariantCulture),
            System.Convert.ToString(parameter, CultureInfo.InvariantCulture),
            StringComparison.Ordinal)
            ? Visibility.Visible
            : Visibility.Collapsed;
}
