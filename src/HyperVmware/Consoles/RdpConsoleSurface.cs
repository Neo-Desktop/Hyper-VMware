using System.Runtime.Versioning;
using System.Windows.Forms;

namespace HyperVmware.Consoles;

/// <summary>
/// A Windows Forms panel that holds the Remote Desktop ActiveX host of a live console.
/// </summary>
/// <remarks>
/// <see cref="AxHost"/> does not support many of the <see cref="Control"/> events, for example DragEnter and DragDrop.
/// When a handler is added to one of these events, AxHost throws <see cref="NotSupportedException"/>.
/// Thus the console adds its handlers to this panel, not to the ActiveX host. The panel accepts file drops.
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class RdpConsoleSurface : Panel
{
    /// <summary>
    /// Makes the panel and puts the ActiveX host in it.
    /// </summary>
    /// <param name="content">The ActiveX host. It must fill the panel (<see cref="DockStyle.Fill"/>).</param>
    public RdpConsoleSurface(Control content)
    {
        AllowDrop = true;
        Controls.Add(content);
    }
}
