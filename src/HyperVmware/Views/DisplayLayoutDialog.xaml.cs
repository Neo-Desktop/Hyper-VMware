using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using HyperVmware.Displays;
using HyperVmware.Services;

namespace HyperVmware.Views;

/// <summary>
/// The "Display Layout" dialog. The user selects the host monitors that the console uses in full screen,
/// and the monitor that is the primary monitor of the guest.
/// </summary>
public partial class DisplayLayoutDialog : Window
{
    private const double MonitorGap = 4;

    private readonly IReadOnlyList<HostMonitor> _monitors;
    private MonitorLayout _custom;

    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="vmName">The virtual machine name.</param>
    /// <param name="layout">The current layout, or null for all monitors.</param>
    public DisplayLayoutDialog(string vmName, MonitorLayout? layout)
    {
        InitializeComponent();
        Intro.Text = $"Select the host monitors that \"{vmName}\" uses in full screen. The guest gets one monitor for each selected monitor.";
        _monitors = HostMonitors.GetAll();
        Layout = layout;

        int primary = _monitors.FirstOrDefault(m => m.IsPrimary)?.Id ?? 0;
        _custom = _monitors.Count == 0
            ? layout ?? MonitorLayout.Single(primary)
            : (layout ?? MonitorLayout.Single(primary)).Normalize(_monitors);

        if (layout is null)
        {
            AllMonitorsOption.IsChecked = true;
        }
        else
        {
            SelectedMonitorsOption.IsChecked = true;
        }

        Loaded += (_, _) => Draw();
    }

    /// <summary>The layout that the user selected. Null means all monitors.</summary>
    public MonitorLayout? Layout { get; private set; }

    /// <summary>
    /// Gives the layout that the dialog shows now.
    /// </summary>
    private MonitorLayout? Current => AllMonitorsOption.IsChecked == true ? null : _custom;

    /// <summary>
    /// Draws the monitors again when the user changes the option.
    /// </summary>
    /// <param name="sender">The option.</param>
    /// <param name="e">Not used.</param>
    private void OnOptionChanged(object sender, RoutedEventArgs e)
    {
        if (IsLoaded)
        {
            Draw();
        }
    }

    /// <summary>
    /// Keeps the layout and closes the dialog.
    /// </summary>
    /// <param name="sender">The OK button.</param>
    /// <param name="e">Not used.</param>
    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        Layout = Current;
        DialogResult = true;
    }

    /// <summary>
    /// Draws each host monitor as a box at a scaled position, and updates the summary text.
    /// A selected monitor is blue. The primary monitor of the guest has the text "Primary".
    /// </summary>
    private void Draw()
    {
        MonitorCanvas.Children.Clear();
        if (_monitors.Count == 0)
        {
            Summary.Text = "Windows gives no monitor information.";
            return;
        }

        MonitorLayout effective = Current ?? MonitorLayout.AllOf(_monitors);
        DisplayRect area = MonitorLayout.BoundsOf(_monitors);
        double scale = Math.Min(MonitorCanvas.Width / area.Width, MonitorCanvas.Height / area.Height);
        double offsetX = (MonitorCanvas.Width - (area.Width * scale)) / 2;
        double offsetY = (MonitorCanvas.Height - (area.Height * scale)) / 2;

        foreach (HostMonitor monitor in _monitors)
        {
            bool selected = effective.Contains(monitor.Id);
            bool primary = effective.PrimaryId == monitor.Id;
            var label = new TextBlock
            {
                Text = $"{monitor.Id + 1}{(primary ? "\nPrimary" : string.Empty)}\n{monitor.Bounds.Width} x {monitor.Bounds.Height}",
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var box = new Border
            {
                Width = Math.Max(1, (monitor.Bounds.Width * scale) - MonitorGap),
                Height = Math.Max(1, (monitor.Bounds.Height * scale) - MonitorGap),
                BorderThickness = new Thickness(1),
                Cursor = Current is null ? Cursors.Arrow : Cursors.Hand,
                ToolTip = $"{monitor.DeviceName}: {monitor.Bounds.Width} x {monitor.Bounds.Height}",
                Child = label,
            };

            // Resource references keep the colors of the palette when the Windows theme changes.
            box.SetResourceReference(Border.BackgroundProperty, selected ? "SelectionBrush" : "ControlBrush");
            box.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            label.SetResourceReference(TextBlock.ForegroundProperty, selected ? "SelectionTextBrush" : "TextBrush");

            int id = monitor.Id;
            box.MouseLeftButtonUp += (_, _) => Change(layout => layout.Toggle(id));
            box.MouseRightButtonUp += (_, _) => Change(layout => layout.WithPrimary(id));
            Canvas.SetLeft(box, offsetX + ((monitor.Bounds.X - area.X) * scale) + (MonitorGap / 2));
            Canvas.SetTop(box, offsetY + ((monitor.Bounds.Y - area.Y) * scale) + (MonitorGap / 2));
            MonitorCanvas.Children.Add(box);
        }

        IReadOnlyList<HostMonitor> used = effective.Resolve(_monitors);
        Summary.Text = used.Count == 1
            ? $"The console uses monitor {used[0].Id + 1}, as the usual full screen."
            : $"The guest gets {used.Count} monitors. Monitor {used[0].Id + 1} is the primary monitor of the guest.";
        Warning.Text = MonitorLayout.IsConnected(used)
            ? string.Empty
            : "The selected monitors do not touch. The guest desktop has a gap between them.";
    }

    /// <summary>
    /// Changes the custom layout and draws it again. A change is possible only with "Use the selected monitors".
    /// </summary>
    /// <param name="change">The change.</param>
    private void Change(Func<MonitorLayout, MonitorLayout> change)
    {
        if (Current is null)
        {
            return;
        }

        _custom = change(_custom);
        Draw();
    }
}
