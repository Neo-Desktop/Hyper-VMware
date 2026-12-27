using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace HyperVmware.Converters;

/// <summary>
/// The base class for one-way converters. <see cref="ConvertBack"/> is not supported.
/// </summary>
public abstract class OneWayConverter : IValueConverter
{
    /// <inheritdoc />
    public abstract object Convert(object? value, Type targetType, object? parameter, CultureInfo culture);

    /// <summary>
    /// Not supported. These converters work in one direction only.
    /// </summary>
    /// <param name="value">Not used.</param>
    /// <param name="targetType">Not used.</param>
    /// <param name="parameter">Not used.</param>
    /// <param name="culture">Not used.</param>
    /// <returns>Does not return.</returns>
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>
/// Changes a value to <see cref="Visibility.Visible"/> when it is not null, and to <see cref="Visibility.Collapsed"/> when it is null.
/// </summary>
public sealed class NullToVisibilityConverter : OneWayConverter
{
    /// <summary>
    /// Gives the visibility for a value.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="targetType">Not used.</param>
    /// <param name="parameter">Not used.</param>
    /// <param name="culture">Not used.</param>
    /// <returns>Visible or Collapsed.</returns>
    public override object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is null ? Visibility.Collapsed : Visibility.Visible;
}

/// <summary>
/// Changes a value to true when it is not null.
/// </summary>
public sealed class NotNullConverter : OneWayConverter
{
    /// <summary>
    /// Gives true when the value is not null.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="targetType">Not used.</param>
    /// <param name="parameter">Not used.</param>
    /// <param name="culture">Not used.</param>
    /// <returns>True or false, boxed.</returns>
    public override object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is not null;
}

/// <summary>
/// Gives true when a value is equal to the converter parameter. Use it to mark the selected item of a group of menu items.
/// </summary>
public sealed class EqualsParameterConverter : OneWayConverter
{
    /// <summary>
    /// Compares the value with the parameter.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="targetType">Not used.</param>
    /// <param name="parameter">The value to compare with.</param>
    /// <param name="culture">Not used.</param>
    /// <returns>True or false, boxed.</returns>
    public override object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Equals(value, parameter);
}
