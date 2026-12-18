using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace HyperVmware.Views;

/// <summary>
/// Gives a text block a tooltip with its full text, but only when the text is cut off (TextTrimming shows "...").
/// Use it in XAML: <c>views:TrimmedTextToolTip.IsEnabled="True"</c>.
/// </summary>
public static class TrimmedTextToolTip
{
    /// <summary>Identifies the IsEnabled attached property.</summary>
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(TrimmedTextToolTip), new PropertyMetadata(false, OnIsEnabledChanged));

    /// <summary>
    /// Gets the IsEnabled value of a text block.
    /// </summary>
    /// <param name="element">The text block.</param>
    /// <returns>True when the text block shows its full text in a tooltip when it is cut off.</returns>
    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    /// <summary>
    /// Sets the IsEnabled value of a text block.
    /// </summary>
    /// <param name="element">The text block.</param>
    /// <param name="value">True to show the full text in a tooltip when it is cut off.</param>
    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    /// <summary>
    /// Gives true when the text of a text block is wider than the text block, so that TextTrimming cuts it off.
    /// </summary>
    /// <param name="block">The text block.</param>
    /// <returns>True when the text is cut off.</returns>
    public static bool IsTrimmed(TextBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (string.IsNullOrEmpty(block.Text) || block.ActualWidth <= 0)
        {
            return false;
        }

        var text = new FormattedText(
            block.Text,
            CultureInfo.CurrentUICulture,
            block.FlowDirection,
            new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch),
            block.FontSize,
            Brushes.Black,
            VisualTreeHelper.GetDpi(block).PixelsPerDip);
        double available = block.ActualWidth - block.Padding.Left - block.Padding.Right;
        return text.WidthIncludingTrailingWhitespace > available + 0.5;
    }

    /// <summary>
    /// Binds the tooltip to the text, and stops the tooltip from opening when the text is not cut off.
    /// </summary>
    /// <param name="d">The text block.</param>
    /// <param name="e">The new value.</param>
    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock block)
        {
            return;
        }

        if ((bool)e.NewValue)
        {
            block.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(TextBlock.Text)) { Source = block });
            block.ToolTipOpening += OnToolTipOpening;
        }
        else
        {
            BindingOperations.ClearBinding(block, FrameworkElement.ToolTipProperty);
            block.ToolTipOpening -= OnToolTipOpening;
        }
    }

    /// <summary>
    /// Cancels the tooltip when the full text shows.
    /// </summary>
    /// <param name="sender">The text block.</param>
    /// <param name="e">The event data.</param>
    private static void OnToolTipOpening(object sender, ToolTipEventArgs e)
    {
        if (sender is TextBlock block && !IsTrimmed(block))
        {
            e.Handled = true;
        }
    }
}
