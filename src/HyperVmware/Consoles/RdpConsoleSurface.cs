using System.Drawing;
using System.Runtime.Versioning;
using System.Windows.Forms;
using HyperVmware.Displays;

namespace HyperVmware.Consoles;

/// <summary>
/// A Windows Forms panel that holds the Remote Desktop ActiveX host of a live console and gives it the position for the scale mode.
/// </summary>
/// <remarks>
/// <see cref="AxHost"/> does not support many of the <see cref="Control"/> events, for example DragEnter and DragDrop.
/// When a handler is added to one of these events, AxHost throws <see cref="NotSupportedException"/>.
/// Thus the console adds its handlers to this panel, not to the ActiveX host. The panel accepts file drops.
/// <para>
/// The ActiveX control always scales the picture to its full window. Thus the panel makes the window of the control smaller
/// to keep the aspect ratio, and shows black bars around it.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class RdpConsoleSurface : Panel
{
    private readonly Control _content;
    private DisplayScaleMode _scaleMode;
    private Size _guestSize;

    /// <summary>
    /// Makes the panel and puts the ActiveX host in it.
    /// </summary>
    /// <param name="content">The ActiveX host. The panel sets its position.</param>
    public RdpConsoleSurface(Control content)
    {
        _content = content;
        content.Dock = DockStyle.None;
        Dock = DockStyle.Fill;
        BackColor = Color.Black;
        AllowDrop = true;
        Controls.Add(content);
    }

    /// <summary>The scale mode.</summary>
    public DisplayScaleMode ScaleMode
    {
        get => _scaleMode;
        set
        {
            _scaleMode = value;
            PerformLayout();
        }
    }

    /// <summary>The resolution of the guest display. An empty size gives the full panel to the control.</summary>
    public Size GuestSize
    {
        get => _guestSize;
        set
        {
            _guestSize = value;

            // The control does not scale a new resolution until its window changes size. When the new position is the same
            // as the old position, a layout does not change the size. Thus make the window one pixel smaller first.
            _content.Height = Math.Max(0, _content.Height - 1);
            PerformLayout();
        }
    }

    /// <summary>
    /// Puts the ActiveX host at the position for the scale mode.
    /// </summary>
    /// <param name="levent">The layout data.</param>
    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        DisplayRect place = DisplayScaling.Place(_scaleMode, _guestSize.Width, _guestSize.Height, ClientSize.Width, ClientSize.Height);
        _content.Bounds = new Rectangle(place.X, place.Y, place.Width, place.Height);
    }
}
