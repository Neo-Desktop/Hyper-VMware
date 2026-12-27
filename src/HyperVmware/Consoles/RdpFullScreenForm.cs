using System.Drawing;
using System.Runtime.Versioning;
using System.Windows.Forms;

namespace HyperVmware.Consoles;

/// <summary>
/// The full-screen window of a live console on one monitor. It borrows the console surface from the tab, and gives it back when it closes.
/// </summary>
/// <remarks>
/// The Remote Desktop control has its own full-screen window, but that window can only stretch the picture to the full monitor or
/// show it at its real size. With this window, the console surface can keep the aspect ratio.
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class RdpFullScreenForm : Form
{
    /// <summary>The time that the bar shows after the window opens.</summary>
    private static readonly TimeSpan FirstBarTime = TimeSpan.FromSeconds(4);

    private readonly Control _surface;
    private readonly Control _home;
    private readonly FlowLayoutPanel _bar;
    private readonly System.Windows.Forms.Timer _pointerPoll;
    private readonly DateTime _firstBarEnd = DateTime.UtcNow + FirstBarTime;

    /// <summary>
    /// Makes the window on the monitor that shows the surface, and moves the surface into it.
    /// </summary>
    /// <param name="surface">The console surface.</param>
    /// <param name="title">The title of the window and of the bar.</param>
    public RdpFullScreenForm(Control surface, string title)
    {
        _surface = surface;
        _home = surface.Parent ?? throw new ArgumentException("The surface has no parent.", nameof(surface));

        _bar = CreateBar(title);
        Text = title;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Black;
        Bounds = Screen.FromControl(surface).Bounds;
        if (Environment.ProcessPath is { } program)
        {
            Icon = Icon.ExtractAssociatedIcon(program);
        }

        Controls.Add(_bar);
        Controls.Add(surface);
        _bar.BringToFront();

        // The Remote Desktop control gets the mouse messages of its area, so the window reads the pointer position.
        _pointerPoll = new System.Windows.Forms.Timer { Interval = 150 };
        _pointerPoll.Tick += (_, _) => UpdateBar();
        _pointerPoll.Start();
    }

    /// <summary>
    /// Gives the surface back to the tab before the window destroys its child controls.
    /// </summary>
    /// <param name="e">The close data.</param>
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        ReturnSurface();
        base.OnFormClosed(e);
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ReturnSurface();
            _pointerPoll.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// Puts the bar in the center of the top edge.
    /// </summary>
    /// <param name="levent">The layout data.</param>
    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);

        // The base constructor can start a layout before the bar exists.
        if (_bar is { } bar)
        {
            bar.Location = new Point((ClientSize.Width - bar.Width) / 2, 0);
        }
    }

    /// <summary>
    /// Moves the surface back to its parent in the tab. A second call does nothing.
    /// </summary>
    private void ReturnSurface()
    {
        if (_surface.Parent == this && !_home.IsDisposed)
        {
            _home.Controls.Add(_surface);
        }
    }

    /// <summary>
    /// Shows the bar at the start and while the pointer is at the top edge or on the bar. Hides it at other times.
    /// </summary>
    private void UpdateBar()
    {
        Point pointer = PointToClient(Cursor.Position);
        bool atEdge = pointer.Y is >= 0 and < 2 && pointer.X >= _bar.Left && pointer.X < _bar.Right;
        bool onBar = _bar.Visible && _bar.Bounds.Contains(pointer);
        _bar.Visible = atEdge || onBar || DateTime.UtcNow < _firstBarEnd;
    }

    /// <summary>
    /// Makes the bar with the title, the minimize button and the exit button, as in VMware Workstation full-screen mode.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <returns>The bar.</returns>
    private FlowLayoutPanel CreateBar(string title)
    {
        var bar = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            BackColor = Color.FromArgb(32, 32, 32),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9F),
            Padding = new Padding(8, 2, 8, 2),
        };
        bar.Controls.Add(new Label { Text = title, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 0, 16, 0), UseMnemonic = false });
        bar.Controls.Add(CreateButton("Minimize", () => WindowState = FormWindowState.Minimized));
        bar.Controls.Add(CreateButton("Exit full screen (Ctrl+Alt+Break)", Close));
        return bar;
    }

    /// <summary>
    /// Makes one button of the bar.
    /// </summary>
    /// <param name="text">The button text.</param>
    /// <param name="click">The action of the button.</param>
    /// <returns>The button.</returns>
    private static Button CreateButton(string text, Action click)
    {
        var button = new Button { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, TabStop = false };
        button.FlatAppearance.BorderColor = Color.DimGray;
        button.Click += (_, _) => click();
        return button;
    }
}
