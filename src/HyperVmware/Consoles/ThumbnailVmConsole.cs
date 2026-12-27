using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HyperVmware.Displays;
using HyperVmware.Services;

namespace HyperVmware.Consoles;

/// <summary>
/// A console that shows the display as a series of pictures from the host thumbnail API.
/// It is view-only and has a low frame rate. The demo mode uses it. It is also the fallback
/// when the Remote Desktop control is not available.
/// </summary>
public sealed class ThumbnailVmConsole : VmConsoleBase
{
    private const int FrameWidth = 1024;
    private const int FrameHeight = 768;
    private static readonly TimeSpan FrameInterval = TimeSpan.FromSeconds(1);

    private readonly IHyperVService _service;
    private readonly DispatcherTimer _timer;
    private readonly Image _image;
    private BitmapSource? _frame;
    private bool _reading;

    /// <summary>
    /// Makes a thumbnail console.
    /// </summary>
    /// <param name="service">The service that gives the pictures.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="vmName">The virtual machine display name.</param>
    public ThumbnailVmConsole(IHyperVService service, string vmId, string vmName)
        : base(vmId, vmName)
    {
        _service = service;
        _image = CreateImage();
        _timer = new DispatcherTimer { Interval = FrameInterval };
        _timer.Tick += async (_, _) => await ReadFrameAsync();
    }

    /// <summary>The last picture of the display.</summary>
    public BitmapSource? Frame
    {
        get => _frame;
        private set => SetProperty(ref _frame, value);
    }

    /// <inheritdoc />
    public override FrameworkElement View => _image;

    /// <inheritdoc />
    public override string KindText => "snapshot view, read-only";

    /// <inheritdoc />
    public override bool SupportsCtrlAltDel => false;

    /// <inheritdoc />
    public override void Connect()
    {
        State = ConsoleState.Connecting;
        ErrorText = null;
        _timer.Start();
        _ = ReadFrameAsync();
    }

    /// <inheritdoc />
    public override void Disconnect()
    {
        _timer.Stop();
        State = ConsoleState.Disconnected;
    }

    /// <inheritdoc />
    protected override FrameworkElement CreateFullScreenView()
        => CreateImage();

    /// <inheritdoc />
    protected override void ApplyScaleMode(DisplayScaleMode mode) => _image.Stretch = ToStretch(mode);

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        _timer.Stop();
    }

    /// <summary>
    /// Gives the WPF stretch value for a scale mode.
    /// </summary>
    /// <param name="mode">The scale mode.</param>
    /// <returns>The stretch value.</returns>
    private static Stretch ToStretch(DisplayScaleMode mode) => mode switch
    {
        DisplayScaleMode.RealSize => Stretch.None,
        DisplayScaleMode.FreeStretch => Stretch.Fill,
        _ => Stretch.Uniform,
    };

    /// <summary>
    /// Makes an image element that shows <see cref="Frame"/>.
    /// </summary>
    /// <returns>The image element.</returns>
    private Image CreateImage()
    {
        var image = new Image { Stretch = ToStretch(ScaleMode) };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        image.SetBinding(Image.SourceProperty, new Binding(nameof(Frame)) { Source = this });
        return image;
    }

    /// <summary>
    /// Reads one picture from the host. A read does not start while the last read is in progress.
    /// </summary>
    /// <returns>A task that completes when the read is done.</returns>
    private async Task ReadFrameAsync()
    {
        if (_reading)
        {
            return;
        }

        _reading = true;
        try
        {
            var thumbnail = await _service.GetThumbnailAsync(VmId, FrameWidth, FrameHeight);
            if (thumbnail is null)
            {
                ErrorText = "The host gives no display picture.";
                Disconnect();
                return;
            }

            Frame = ScreenshotStore.ToBitmap(thumbnail);
            State = ConsoleState.Connected;
        }
        catch (HyperVServiceException ex)
        {
            ErrorText = ex.Message;
            Disconnect();
        }
        finally
        {
            _reading = false;
        }
    }
}
