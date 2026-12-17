using HyperVmware.Services;

namespace HyperVmware.Vnc;

/// <summary>
/// One picture of a display: 32-bit 0x00RRGGBB pixels. A frame does not change after it is made.
/// </summary>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="Pixels">The pixels, row by row from the top.</param>
/// <param name="Version">A number that increases for each new frame.</param>
public sealed record VmFrame(int Width, int Height, uint[] Pixels, long Version);

/// <summary>
/// Reads the display of one virtual machine from the host thumbnail API, at the real display resolution,
/// and gives the frames to all VNC clients of that virtual machine. The source reads only while it has clients.
/// </summary>
public sealed class VmFrameSource : IDisposable
{
    /// <summary>The shortest time between two reads. 150 ms gives about 6 frames each second.</summary>
    private static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(150);

    /// <summary>The time between two reads of the display resolution.</summary>
    private static readonly TimeSpan SizeInterval = TimeSpan.FromSeconds(2);

    /// <summary>Changes RGB 565 to 0x00RRGGBB. The table has an entry for each 16-bit value.</summary>
    private static readonly uint[] Rgb565ToRgb = BuildTable();

    private readonly IHyperVService _service;
    private readonly IVmInputService _input;
    private readonly string _vmId;
    private readonly object _lock = new();
    private TaskCompletionSource _next = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private CancellationTokenSource? _loop;
    private int _clients;
    private VmFrame _frame;

    /// <summary>
    /// Makes a frame source. It does not read until a client is added.
    /// </summary>
    /// <param name="service">The service that gives the display pictures.</param>
    /// <param name="input">The service that gives the display size.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    public VmFrameSource(IHyperVService service, IVmInputService input, string vmId)
    {
        _service = service;
        _input = input;
        _vmId = vmId;
        _frame = new VmFrame(640, 480, new uint[640 * 480], 0);
    }

    /// <summary>The last frame.</summary>
    public VmFrame Current
    {
        get
        {
            lock (_lock)
            {
                return _frame;
            }
        }
    }

    /// <summary>
    /// Adds a client. The first client starts the reads. Call <see cref="RemoveClient"/> when the client goes.
    /// </summary>
    public void AddClient()
    {
        lock (_lock)
        {
            if (_clients++ == 0)
            {
                _loop = new CancellationTokenSource();
                CancellationToken token = _loop.Token;
                _ = Task.Run(() => RunAsync(token));
            }
        }
    }

    /// <summary>
    /// Removes a client. The reads stop when the last client goes.
    /// </summary>
    public void RemoveClient()
    {
        lock (_lock)
        {
            if (--_clients == 0)
            {
                _loop?.Cancel();
                _loop = null;
            }
        }
    }

    /// <summary>
    /// Waits for a frame that is newer than a version.
    /// </summary>
    /// <param name="version">The version that the caller has.</param>
    /// <param name="cancellationToken">Token to stop the wait.</param>
    /// <returns>The newer frame.</returns>
    public async Task<VmFrame> WaitForNewerAsync(long version, CancellationToken cancellationToken)
    {
        while (true)
        {
            Task wait;
            lock (_lock)
            {
                if (_frame.Version > version)
                {
                    return _frame;
                }

                wait = _next.Task;
            }

            await wait.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Stops the reads.
    /// </summary>
    public void Dispose()
    {
        lock (_lock)
        {
            _loop?.Cancel();
            _loop = null;
            _clients = 0;
        }
    }

    /// <summary>
    /// Reads frames until the token is cancelled. A frame that is the same as the last frame is not published.
    /// </summary>
    /// <param name="token">Token to stop the reads.</param>
    /// <returns>A task that completes when the reads stop.</returns>
    private async Task RunAsync(CancellationToken token)
    {
        (int Width, int Height) size = (Current.Width, Current.Height);
        DateTime sizeRead = DateTime.MinValue;

        while (!token.IsCancellationRequested)
        {
            DateTime started = DateTime.UtcNow;
            try
            {
                if (started - sizeRead >= SizeInterval)
                {
                    size = await _input.GetDisplaySizeAsync(_vmId).ConfigureAwait(false) ?? size;
                    sizeRead = started;
                }

                var thumbnail = await _service.GetThumbnailAsync(_vmId, size.Width, size.Height, token).ConfigureAwait(false);
                if (thumbnail is not null)
                {
                    Publish(thumbnail.Width, thumbnail.Height, Convert(thumbnail.Rgb565, thumbnail.Width * thumbnail.Height));
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (HyperVServiceException)
            {
                // The virtual machine is off or the host is busy. Try again at the next interval.
            }

            TimeSpan wait = MinInterval - (DateTime.UtcNow - started);
            if (wait > TimeSpan.Zero)
            {
                try
                {
                    await Task.Delay(wait, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Makes a new frame current and wakes the waiting clients, when the pixels or the size changed.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="pixels">The pixels.</param>
    private void Publish(int width, int height, uint[] pixels)
    {
        TaskCompletionSource done;
        lock (_lock)
        {
            if (width == _frame.Width && height == _frame.Height && pixels.AsSpan().SequenceEqual(_frame.Pixels))
            {
                return;
            }

            _frame = new VmFrame(width, height, pixels, _frame.Version + 1);
            done = _next;
            _next = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        done.TrySetResult();
    }

    /// <summary>
    /// Changes RGB 565 pixels (little-endian) to 0x00RRGGBB pixels with the lookup table.
    /// </summary>
    /// <param name="rgb565">The source bytes.</param>
    /// <param name="count">The number of pixels.</param>
    /// <returns>The new pixel array.</returns>
    private static uint[] Convert(byte[] rgb565, int count)
    {
        var pixels = new uint[count];
        ReadOnlySpan<ushort> source = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ushort>(rgb565.AsSpan(0, count * 2));
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = Rgb565ToRgb[source[i]];
        }

        return pixels;
    }

    /// <summary>
    /// Makes the RGB 565 to 0x00RRGGBB table. Each channel is scaled to the full 0-255 range.
    /// </summary>
    /// <returns>The table with 65536 entries.</returns>
    private static uint[] BuildTable()
    {
        var table = new uint[65536];
        for (int v = 0; v < table.Length; v++)
        {
            uint r = (uint)((v >> 11) & 0x1F), g = (uint)((v >> 5) & 0x3F), b = (uint)(v & 0x1F);
            r = (r << 3) | (r >> 2);
            g = (g << 2) | (g >> 4);
            b = (b << 3) | (b >> 2);
            table[v] = (r << 16) | (g << 8) | b;
        }

        return table;
    }
}
