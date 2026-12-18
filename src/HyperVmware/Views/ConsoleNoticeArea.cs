using System.Collections;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using HyperVmware.Displays;

namespace HyperVmware.Views;

/// <summary>
/// Shows the messages of a console in boxes at the bottom-right corner of its area, as the information boxes of
/// VMware Workstation. Put this element over the console, with the same size.
/// </summary>
/// <remarks>
/// The Remote Desktop control of the console is a child window. A child window covers all WPF content in its area
/// (the "airspace" rule of WPF). Thus the boxes are in a <see cref="Popup"/>, which is a window of its own. A popup stays on top
/// of other programs, so it shows only while the main window is active and not minimized. It moves when the window moves.
/// </remarks>
public sealed class ConsoleNoticeArea : FrameworkElement
{
    /// <summary>Identifies the <see cref="Notices"/> dependency property.</summary>
    public static readonly DependencyProperty NoticesProperty = DependencyProperty.Register(
        nameof(Notices), typeof(ConsoleNoticeList), typeof(ConsoleNoticeArea),
        new PropertyMetadata(null, (d, e) => ((ConsoleNoticeArea)d).OnNoticesChanged(e.OldValue as ConsoleNoticeList)));

    /// <summary>The distance between the boxes and the edges of the console, in pixels.</summary>
    private const double EdgeGap = 12;

    private readonly Popup _popup;
    private readonly ConsoleNoticePanel _panel = new();
    private readonly DispatcherTimer _expiry = new() { Interval = TimeSpan.FromSeconds(1) };
    private Window? _window;

    /// <summary>
    /// Makes the area and its popup.
    /// </summary>
    public ConsoleNoticeArea()
    {
        IsHitTestVisible = false;
        _popup = new Popup
        {
            Child = _panel,
            PlacementTarget = this,
            Placement = PlacementMode.Custom,
            CustomPopupPlacementCallback = PlaceBottomRight,
            AllowsTransparency = true,
            StaysOpen = true,
        };
        AddLogicalChild(_popup);
        _expiry.Tick += (_, _) => Notices?.RemoveExpired(DateTime.UtcNow);
        Loaded += (_, _) => AttachWindow();
        Unloaded += (_, _) => DetachWindow();
        IsVisibleChanged += (_, _) => UpdatePopup();
        SizeChanged += (_, _) => Reposition();
    }

    /// <summary>The messages to show.</summary>
    public ConsoleNoticeList? Notices
    {
        get => (ConsoleNoticeList?)GetValue(NoticesProperty);
        set => SetValue(NoticesProperty, value);
    }

    /// <inheritdoc />
    protected override IEnumerator LogicalChildren => new[] { _popup }.GetEnumerator();

    /// <summary>
    /// Gives the position of the popup: its bottom-right corner at the bottom-right corner of the area, with a gap.
    /// </summary>
    /// <param name="popupSize">The size of the popup.</param>
    /// <param name="targetSize">The size of the area.</param>
    /// <param name="offset">Not used.</param>
    /// <returns>One position.</returns>
    private static CustomPopupPlacement[] PlaceBottomRight(Size popupSize, Size targetSize, Point offset) =>
    [
        new CustomPopupPlacement(
            new Point(Math.Max(0, targetSize.Width - popupSize.Width - EdgeGap), Math.Max(0, targetSize.Height - popupSize.Height - EdgeGap)),
            PopupPrimaryAxis.None),
    ];

    /// <summary>
    /// Follows a new message list.
    /// </summary>
    /// <param name="old">The old list, or null.</param>
    private void OnNoticesChanged(ConsoleNoticeList? old)
    {
        if (old is not null)
        {
            old.CollectionChanged -= OnCollectionChanged;
        }

        if (Notices is { } notices)
        {
            notices.CollectionChanged += OnCollectionChanged;
        }

        _panel.Notices = Notices;
        UpdatePopup();
    }

    /// <summary>
    /// Opens or closes the popup when the list changes, and places it again after the layout, because its height changed.
    /// </summary>
    /// <param name="sender">The list.</param>
    /// <param name="e">Not used.</param>
    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        UpdatePopup();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Reposition));
    }

    /// <summary>
    /// Follows the window that holds the area: its position, its state and its activation.
    /// </summary>
    private void AttachWindow()
    {
        DetachWindow();
        _window = Window.GetWindow(this);
        if (_window is not null)
        {
            _window.LocationChanged += OnWindowChanged;
            _window.StateChanged += OnWindowChanged;
            _window.Activated += OnWindowChanged;
            _window.Deactivated += OnWindowChanged;
        }

        UpdatePopup();
    }

    /// <summary>
    /// Stops following the window and closes the popup.
    /// </summary>
    private void DetachWindow()
    {
        if (_window is not null)
        {
            _window.LocationChanged -= OnWindowChanged;
            _window.StateChanged -= OnWindowChanged;
            _window.Activated -= OnWindowChanged;
            _window.Deactivated -= OnWindowChanged;
            _window = null;
        }

        UpdatePopup();
    }

    /// <summary>
    /// Opens, closes or moves the popup after a change of the window.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">Not used.</param>
    private void OnWindowChanged(object? sender, EventArgs e)
    {
        UpdatePopup();
        Reposition();
    }

    /// <summary>
    /// Opens the popup when there are messages, the area shows and the window is active and not minimized. Otherwise closes it.
    /// The expiry timer runs only while the popup is open.
    /// </summary>
    private void UpdatePopup()
    {
        bool open = Notices is { Count: > 0 }
            && IsVisible
            && _window is { IsActive: true }
            && _window.WindowState != WindowState.Minimized;
        _popup.IsOpen = open;
        _expiry.IsEnabled = open;
    }

    /// <summary>
    /// Makes the popup calculate its position again. A popup does not follow its target when the window moves.
    /// </summary>
    private void Reposition()
    {
        if (_popup.IsOpen)
        {
            double offset = _popup.HorizontalOffset;
            _popup.HorizontalOffset = offset + 1;
            _popup.HorizontalOffset = offset;
        }
    }
}
