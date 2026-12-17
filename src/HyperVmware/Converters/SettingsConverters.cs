using System.Globalization;
using System.Windows.Data;

namespace HyperVmware.Converters;

/// <summary>
/// Changes a size in megabytes to its base-2 logarithm and back. The memory slider uses it,
/// so that each tick is double the size of the tick before it.
/// </summary>
public sealed class Log2Converter : IValueConverter
{
    /// <summary>
    /// Changes megabytes to the slider position.
    /// </summary>
    /// <param name="value">The size in megabytes.</param>
    /// <param name="targetType">Not used.</param>
    /// <param name="parameter">Not used.</param>
    /// <param name="culture">Not used.</param>
    /// <returns>The base-2 logarithm, or zero for a value that is not positive.</returns>
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        double mb = System.Convert.ToDouble(value, CultureInfo.InvariantCulture);
        return mb > 0 ? Math.Log2(mb) : 0.0;
    }

    /// <summary>
    /// Changes the slider position to megabytes.
    /// </summary>
    /// <param name="value">The slider position.</param>
    /// <param name="targetType">The type of the source property.</param>
    /// <param name="parameter">Not used.</param>
    /// <param name="culture">Not used.</param>
    /// <returns>The size in megabytes, as the source type.</returns>
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        double mb = Math.Round(Math.Pow(2, System.Convert.ToDouble(value, CultureInfo.InvariantCulture)));
        return System.Convert.ChangeType(mb, Nullable.GetUnderlyingType(targetType) ?? targetType, CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// Gives the opposite of a Boolean value, in both directions.
/// </summary>
public sealed class InverseBoolConverter : IValueConverter
{
    /// <summary>
    /// Gives the opposite value.
    /// </summary>
    /// <param name="value">The Boolean value.</param>
    /// <param name="targetType">Not used.</param>
    /// <param name="parameter">Not used.</param>
    /// <param name="culture">Not used.</param>
    /// <returns>True when the value is false.</returns>
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;

    /// <summary>
    /// Gives the opposite value.
    /// </summary>
    /// <param name="value">The Boolean value.</param>
    /// <param name="targetType">Not used.</param>
    /// <param name="parameter">Not used.</param>
    /// <param name="culture">Not used.</param>
    /// <returns>True when the value is false.</returns>
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}
