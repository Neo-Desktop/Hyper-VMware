using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using HyperVmware.Models;

namespace HyperVmware.Converters;

/// <summary>
/// Changes a <see cref="VmState"/> to the color of its state indicator.
/// Green is on, gray is off, amber is saved or paused, blue is a transition.
/// </summary>
public sealed class StateToBrushConverter : IValueConverter
{
    private static readonly Brush On = Freeze(new SolidColorBrush(Color.FromRgb(0x3C, 0x8D, 0x2F)));
    private static readonly Brush Off = Freeze(new SolidColorBrush(Color.FromRgb(0x8C, 0x8C, 0x8C)));
    private static readonly Brush Suspended = Freeze(new SolidColorBrush(Color.FromRgb(0xE0, 0x9A, 0x00)));
    private static readonly Brush Transition = Freeze(new SolidColorBrush(Color.FromRgb(0x00, 0x79, 0xB8)));
    private static readonly Brush Unknown = Freeze(new SolidColorBrush(Color.FromRgb(0xC2, 0x1D, 0x00)));

    /// <summary>
    /// Gives the brush for a state.
    /// </summary>
    /// <param name="value">The <see cref="VmState"/>.</param>
    /// <param name="targetType">Not used.</param>
    /// <param name="parameter">Not used.</param>
    /// <param name="culture">Not used.</param>
    /// <returns>The brush.</returns>
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        VmState.Running => On,
        VmState.Off => Off,
        VmState.Saved or VmState.Paused => Suspended,
        VmState.Starting or VmState.Stopping or VmState.ShuttingDown
            or VmState.Saving or VmState.Pausing or VmState.Resuming => Transition,
        _ => Unknown,
    };

    /// <summary>
    /// Not supported. This converter works in one direction only.
    /// </summary>
    /// <param name="value">Not used.</param>
    /// <param name="targetType">Not used.</param>
    /// <param name="parameter">Not used.</param>
    /// <param name="culture">Not used.</param>
    /// <returns>Does not return.</returns>
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();

    /// <summary>
    /// Freezes a brush so that all threads can use it, and gives it back.
    /// </summary>
    /// <param name="brush">The brush to freeze.</param>
    /// <returns>The same brush, frozen.</returns>
    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
