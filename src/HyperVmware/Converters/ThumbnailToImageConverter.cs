using System.Globalization;
using System.Windows;
using HyperVmware.Models;
using HyperVmware.Services;

namespace HyperVmware.Converters;

/// <summary>
/// Changes a <see cref="VmThumbnail"/> (raw RGB 565 pixels) to a WPF image. A null value gives no image.
/// </summary>
public sealed class ThumbnailToImageConverter : OneWayConverter
{
    /// <inheritdoc />
    public override object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is VmThumbnail thumbnail ? ScreenshotStore.ToBitmap(thumbnail) : DependencyProperty.UnsetValue;
}
