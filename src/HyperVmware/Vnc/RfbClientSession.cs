using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;
using HyperVmware.Services;

namespace HyperVmware.Vnc;

/// <summary>
/// One VNC client connection (RFB protocol 3.3, 3.7 and 3.8, RFC 6143). The session sends the display of a
/// virtual machine with the Raw or Zlib encoding, and sends the keyboard and pointer events of the client to the virtual machine.
/// </summary>
internal sealed class RfbClientSession
{
    private const int EncodingRaw = 0;
    private const int EncodingZlib = 6;
    private const int EncodingDesktopSize = -223;
    private const int TileSize = 64;
    private static readonly TimeSpan FirstFrameTimeout = TimeSpan.FromSeconds(3);

    private readonly TcpClient _client;
    private readonly Stream _stream;
    private readonly VmFrameSource _source;
    private readonly IVmInputService _input;
    private readonly string _vmId;
    private readonly string _name;
    private readonly string? _password;
    private readonly SemaphoreSlim _requests = new(0);
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly Channel<InputEvent> _inputQueue = Channel.CreateUnbounded<InputEvent>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });

    private readonly object _stateLock = new();
    private RfbPixelFormat _format = RfbPixelFormat.Native;
    private int _encoding = EncodingRaw;
    private bool _desktopSize;
    private bool _requestPending;
    private bool _requestFull;

    private MemoryStream? _zlibBuffer;
    private ZLibStream? _zlib;

    /// <summary>
    /// Makes a session for an accepted client.
    /// </summary>
    /// <param name="client">The accepted TCP client.</param>
    /// <param name="source">The display frames of the virtual machine.</param>
    /// <param name="input">The service that sends input to the virtual machine.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="name">The desktop name that the client shows.</param>
    /// <param name="password">The VNC password, or null for no authentication.</param>
    public RfbClientSession(TcpClient client, VmFrameSource source, IVmInputService input, string vmId, string name, string? password)
    {
        _client = client;
        _client.NoDelay = true;
        _stream = client.GetStream();
        _source = source;
        _input = input;
        _vmId = vmId;
        _name = name;
        _password = password;
    }

    /// <summary>The address of the client, for the status text.</summary>
    public string RemoteAddress => _client.Client.RemoteEndPoint?.ToString() ?? "unknown";

    /// <summary>
    /// Runs the session until the client disconnects, an error occurs or the token is cancelled.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the session.</param>
    /// <returns>A task that completes when the session ends.</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        _source.AddClient();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            if (!await HandshakeAsync(linked.Token).ConfigureAwait(false))
            {
                return;
            }

            Task reader = ReadLoopAsync(linked.Token);
            Task sender = SendLoopAsync(linked.Token);
            Task inputs = InputLoopAsync(linked.Token);
            await Task.WhenAny(reader, sender, inputs).ConfigureAwait(false);
            linked.Cancel();
            await Task.WhenAll(reader, sender, inputs).ContinueWith(_ => { }, TaskScheduler.Default).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // The client disconnected or the server stopped.
        }
        finally
        {
            _source.RemoveClient();
            _zlib?.Dispose();
            _zlibBuffer?.Dispose();
            _client.Dispose();
            _requests.Dispose();
            _writeLock.Dispose();
        }
    }

    /// <summary>
    /// Does the protocol version, security and initialization steps.
    /// </summary>
    /// <param name="ct">Token to stop the operation.</param>
    /// <returns>True when the client is authenticated and initialized.</returns>
    private async Task<bool> HandshakeAsync(CancellationToken ct)
    {
        await _stream.WriteAsync(Encoding.ASCII.GetBytes("RFB 003.008\n"), ct).ConfigureAwait(false);
        byte[] version = new byte[12];
        await _stream.ReadExactlyAsync(version, ct).ConfigureAwait(false);
        int minor = int.TryParse(Encoding.ASCII.GetString(version, 8, 3), out int m) ? m : 3;
        minor = minor >= 8 ? 8 : minor == 7 ? 7 : 3;

        byte securityType = (byte)(_password is null ? 1 : 2);
        if (minor == 3)
        {
            await WriteUInt32Async(securityType, ct).ConfigureAwait(false);
        }
        else
        {
            await _stream.WriteAsync(new byte[] { 1, securityType }, ct).ConfigureAwait(false);
            byte[] chosen = new byte[1];
            await _stream.ReadExactlyAsync(chosen, ct).ConfigureAwait(false);
            if (chosen[0] != securityType)
            {
                return false;
            }
        }

        if (securityType == 2)
        {
            byte[] challenge = VncAuth.NewChallenge();
            await _stream.WriteAsync(challenge, ct).ConfigureAwait(false);
            byte[] response = new byte[16];
            await _stream.ReadExactlyAsync(response, ct).ConfigureAwait(false);
            bool ok = VncAuth.Verify(_password!, challenge, response);
            await WriteUInt32Async(ok ? 0u : 1u, ct).ConfigureAwait(false);
            if (!ok)
            {
                if (minor >= 8)
                {
                    await WriteStringAsync("Authentication failed.", ct).ConfigureAwait(false);
                }

                return false;
            }
        }
        else if (minor >= 8)
        {
            await WriteUInt32Async(0, ct).ConfigureAwait(false);
        }

        // ClientInit: the shared flag. All sessions share the display, so the value is not used.
        byte[] shared = new byte[1];
        await _stream.ReadExactlyAsync(shared, ct).ConfigureAwait(false);

        VmFrame frame = _source.Current;
        if (frame.Version == 0)
        {
            try
            {
                frame = await _source.WaitForNewerAsync(0, ct).WaitAsync(FirstFrameTimeout, ct).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // Start with the empty frame. The first update can change the size.
            }
        }

        byte[] name = Encoding.UTF8.GetBytes(_name);
        byte[] init = new byte[24 + name.Length];
        BinaryPrimitives.WriteUInt16BigEndian(init, (ushort)frame.Width);
        BinaryPrimitives.WriteUInt16BigEndian(init.AsSpan(2), (ushort)frame.Height);
        RfbPixelFormat.Native.Write(init.AsSpan(4, 16));
        BinaryPrimitives.WriteUInt32BigEndian(init.AsSpan(20), (uint)name.Length);
        name.CopyTo(init, 24);
        await _stream.WriteAsync(init, ct).ConfigureAwait(false);
        _clientWidth = frame.Width;
        _clientHeight = frame.Height;
        return true;
    }

    private int _clientWidth;
    private int _clientHeight;

    /// <summary>
    /// Reads client messages until the client disconnects.
    /// </summary>
    /// <param name="ct">Token to stop the loop.</param>
    /// <returns>A task that completes when the loop ends.</returns>
    private async Task ReadLoopAsync(CancellationToken ct)
    {
        byte[] head = new byte[20];
        while (!ct.IsCancellationRequested)
        {
            await _stream.ReadExactlyAsync(head.AsMemory(0, 1), ct).ConfigureAwait(false);
            switch (head[0])
            {
                case 0: // SetPixelFormat
                    await _stream.ReadExactlyAsync(head.AsMemory(0, 19), ct).ConfigureAwait(false);
                    var format = RfbPixelFormat.Read(head.AsSpan(3, 16));
                    if (!format.IsSupported)
                    {
                        return;
                    }

                    lock (_stateLock)
                    {
                        _format = format;
                    }

                    break;

                case 2: // SetEncodings
                    await _stream.ReadExactlyAsync(head.AsMemory(0, 3), ct).ConfigureAwait(false);
                    int count = BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(1));
                    byte[] list = new byte[count * 4];
                    await _stream.ReadExactlyAsync(list, ct).ConfigureAwait(false);
                    SetEncodings(list);
                    break;

                case 3: // FramebufferUpdateRequest
                    await _stream.ReadExactlyAsync(head.AsMemory(0, 9), ct).ConfigureAwait(false);
                    lock (_stateLock)
                    {
                        _requestFull |= head[0] == 0;
                        if (!_requestPending)
                        {
                            _requestPending = true;
                            _requests.Release();
                        }
                    }

                    break;

                case 4: // KeyEvent
                    await _stream.ReadExactlyAsync(head.AsMemory(0, 7), ct).ConfigureAwait(false);
                    int vk = KeysymMap.ToVirtualKey(BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(3)));
                    if (vk != 0)
                    {
                        _inputQueue.Writer.TryWrite(InputEvent.Key(vk, head[0] != 0));
                    }

                    break;

                case 5: // PointerEvent
                    await _stream.ReadExactlyAsync(head.AsMemory(0, 5), ct).ConfigureAwait(false);
                    _inputQueue.Writer.TryWrite(InputEvent.Pointer(
                        (PointerButtons)head[0],
                        BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(1)),
                        BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(3))));
                    break;

                case 6: // ClientCutText: read and ignore. The guest clipboard is not available through Hyper-V WMI.
                    await _stream.ReadExactlyAsync(head.AsMemory(0, 7), ct).ConfigureAwait(false);
                    uint length = BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(3));
                    byte[] skip = new byte[Math.Min(length, 65536u)];
                    for (uint left = length; left > 0;)
                    {
                        int part = (int)Math.Min(left, (uint)skip.Length);
                        await _stream.ReadExactlyAsync(skip.AsMemory(0, part), ct).ConfigureAwait(false);
                        left -= (uint)part;
                    }

                    break;

                default:
                    // An unknown message has an unknown length. The session cannot continue.
                    return;
            }
        }
    }

    /// <summary>
    /// Records the encodings of the client. The first of Zlib and Raw in the client's order is used.
    /// </summary>
    /// <param name="list">The encodings, as big-endian 32-bit numbers.</param>
    private void SetEncodings(byte[] list)
    {
        int chosen = EncodingRaw;
        bool desktopSize = false;
        bool found = false;
        for (int i = 0; i < list.Length; i += 4)
        {
            int encoding = BinaryPrimitives.ReadInt32BigEndian(list.AsSpan(i));
            if (encoding == EncodingDesktopSize)
            {
                desktopSize = true;
            }
            else if (!found && encoding is EncodingZlib or EncodingRaw)
            {
                chosen = encoding;
                found = true;
            }
        }

        lock (_stateLock)
        {
            _encoding = chosen;
            _desktopSize = desktopSize;
        }
    }

    /// <summary>
    /// Answers framebuffer update requests. An incremental request waits for a new frame and sends only the changed tiles.
    /// </summary>
    /// <param name="ct">Token to stop the loop.</param>
    /// <returns>A task that completes when the loop ends.</returns>
    private async Task SendLoopAsync(CancellationToken ct)
    {
        uint[]? lastSent = null;
        long sentVersion = -1;

        while (!ct.IsCancellationRequested)
        {
            await _requests.WaitAsync(ct).ConfigureAwait(false);
            bool full;
            lock (_stateLock)
            {
                full = _requestFull || lastSent is null;
            }

            VmFrame frame = full ? _source.Current : await _source.WaitForNewerAsync(sentVersion, ct).ConfigureAwait(false);

            RfbPixelFormat format;
            int encoding;
            bool desktopSize;
            lock (_stateLock)
            {
                _requestPending = false;
                _requestFull = false;
                format = _format;
                encoding = _encoding;
                desktopSize = _desktopSize;
            }

            var rects = new List<(int X, int Y, int W, int H)>();
            bool resized = frame.Width != _clientWidth || frame.Height != _clientHeight;
            if (resized && desktopSize)
            {
                _clientWidth = frame.Width;
                _clientHeight = frame.Height;
                full = true;
            }

            int w = Math.Min(frame.Width, _clientWidth), h = Math.Min(frame.Height, _clientHeight);
            if (full || resized || lastSent is null || lastSent.Length != frame.Pixels.Length)
            {
                rects.Add((0, 0, w, h));
            }
            else
            {
                FindChangedTiles(lastSent, frame.Pixels, frame.Width, w, h, rects);
            }

            await SendUpdateAsync(frame, rects, format, encoding, resized && desktopSize, ct).ConfigureAwait(false);
            lastSent = frame.Pixels;
            sentVersion = frame.Version;
        }
    }

    /// <summary>
    /// Finds the tiles that changed between two frames of the same size, and joins tiles that touch in a tile row.
    /// </summary>
    /// <param name="old">The old pixels.</param>
    /// <param name="now">The new pixels.</param>
    /// <param name="stride">The frame width.</param>
    /// <param name="w">The width to check.</param>
    /// <param name="h">The height to check.</param>
    /// <param name="rects">The list that gets the changed rectangles.</param>
    private static void FindChangedTiles(uint[] old, uint[] now, int stride, int w, int h, List<(int X, int Y, int W, int H)> rects)
    {
        for (int ty = 0; ty < h; ty += TileSize)
        {
            int th = Math.Min(TileSize, h - ty);
            int runStart = -1;
            for (int tx = 0; tx <= w; tx += TileSize)
            {
                bool changed = false;
                if (tx < w)
                {
                    int tw = Math.Min(TileSize, w - tx);
                    for (int row = ty; row < ty + th && !changed; row++)
                    {
                        int offset = row * stride + tx;
                        changed = !old.AsSpan(offset, tw).SequenceEqual(now.AsSpan(offset, tw));
                    }
                }

                if (changed && runStart < 0)
                {
                    runStart = tx;
                }
                else if (!changed && runStart >= 0)
                {
                    rects.Add((runStart, ty, Math.Min(tx, w) - runStart, th));
                    runStart = -1;
                }
            }
        }
    }

    /// <summary>
    /// Sends one FramebufferUpdate message with the rectangles.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <param name="rects">The rectangles to send. Can be empty.</param>
    /// <param name="format">The client pixel format.</param>
    /// <param name="encoding">Raw or Zlib.</param>
    /// <param name="announceSize">True to send a DesktopSize rectangle first.</param>
    /// <param name="ct">Token to stop the operation.</param>
    /// <returns>A task that completes when the message is sent.</returns>
    private async Task SendUpdateAsync(
        VmFrame frame, List<(int X, int Y, int W, int H)> rects, RfbPixelFormat format, int encoding, bool announceSize, CancellationToken ct)
    {
        using MemoryStream message = BuildUpdate(frame, rects, format, encoding, announceSize);
        await _writeLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            message.Position = 0;
            await message.CopyToAsync(_stream, ct).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    /// <summary>
    /// Builds one FramebufferUpdate message in memory.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <param name="rects">The rectangles to send. Can be empty.</param>
    /// <param name="format">The client pixel format.</param>
    /// <param name="encoding">Raw or Zlib.</param>
    /// <param name="announceSize">True to send a DesktopSize rectangle first.</param>
    /// <returns>The message bytes.</returns>
    private MemoryStream BuildUpdate(
        VmFrame frame, List<(int X, int Y, int W, int H)> rects, RfbPixelFormat format, int encoding, bool announceSize)
    {
        var message = new MemoryStream();
        Span<byte> header = stackalloc byte[12];
        header[0] = 0;
        header[1] = 0;
        BinaryPrimitives.WriteUInt16BigEndian(header[2..], (ushort)(rects.Count + (announceSize ? 1 : 0)));
        message.Write(header[..4]);

        if (announceSize)
        {
            WriteRectHeader(header, 0, 0, frame.Width, frame.Height, EncodingDesktopSize);
            message.Write(header);
        }

        byte[] pixels = Array.Empty<byte>();
        foreach ((int x, int y, int w, int h) in rects)
        {
            int size = w * h * format.BytesPerPixel;
            if (pixels.Length < size)
            {
                pixels = new byte[size];
            }

            format.WriteRect(frame.Pixels, frame.Width, x, y, w, h, pixels);
            WriteRectHeader(header, x, y, w, h, encoding);
            message.Write(header);

            if (encoding == EncodingZlib)
            {
                WriteZlib(message, pixels.AsSpan(0, size));
            }
            else
            {
                message.Write(pixels, 0, size);
            }
        }

        return message;
    }

    /// <summary>
    /// Writes a rectangle header: position, size and encoding.
    /// </summary>
    /// <param name="header">A 12-byte buffer.</param>
    /// <param name="x">The left edge.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="w">The width.</param>
    /// <param name="h">The height.</param>
    /// <param name="encoding">The encoding number.</param>
    private static void WriteRectHeader(Span<byte> header, int x, int y, int w, int h, int encoding)
    {
        BinaryPrimitives.WriteUInt16BigEndian(header, (ushort)x);
        BinaryPrimitives.WriteUInt16BigEndian(header[2..], (ushort)y);
        BinaryPrimitives.WriteUInt16BigEndian(header[4..], (ushort)w);
        BinaryPrimitives.WriteUInt16BigEndian(header[6..], (ushort)h);
        BinaryPrimitives.WriteInt32BigEndian(header[8..], encoding);
    }

    /// <summary>
    /// Writes Zlib-encoded pixel data: a 32-bit length and the compressed bytes. One zlib stream is used for the
    /// whole session, as the Zlib encoding requires, with a sync flush after each rectangle.
    /// </summary>
    /// <param name="message">The message stream.</param>
    /// <param name="data">The raw pixel bytes.</param>
    private void WriteZlib(Stream message, ReadOnlySpan<byte> data)
    {
        _zlibBuffer ??= new MemoryStream();
        _zlib ??= new ZLibStream(_zlibBuffer, CompressionLevel.Fastest, leaveOpen: true);
        _zlibBuffer.SetLength(0);
        _zlib.Write(data);
        _zlib.Flush();

        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)_zlibBuffer.Length);
        message.Write(length);
        message.Write(_zlibBuffer.GetBuffer(), 0, (int)_zlibBuffer.Length);
    }

    /// <summary>
    /// Sends the input events to the virtual machine, in order. Pointer moves that are followed by another
    /// move with the same buttons are dropped, so that a slow host does not fall behind the client.
    /// </summary>
    /// <param name="ct">Token to stop the loop.</param>
    /// <returns>A task that completes when the loop ends.</returns>
    private async Task InputLoopAsync(CancellationToken ct)
    {
        var batch = new List<InputEvent>();
        PointerButtons buttons = PointerButtons.None;
        ChannelReader<InputEvent> reader = _inputQueue.Reader;

        while (await reader.WaitToReadAsync(ct).ConfigureAwait(false))
        {
            batch.Clear();
            while (reader.TryRead(out InputEvent item))
            {
                batch.Add(item);
            }

            for (int i = 0; i < batch.Count; i++)
            {
                InputEvent e = batch[i];
                if (e.IsKey)
                {
                    await _input.SendKeyAsync(_vmId, e.VirtualKey, e.Down).ConfigureAwait(false);
                    continue;
                }

                bool superseded = i + 1 < batch.Count && !batch[i + 1].IsKey && batch[i + 1].Buttons == e.Buttons && e.Buttons == buttons;
                if (superseded)
                {
                    continue;
                }

                await _input.SendPointerAsync(_vmId, e.X, e.Y, buttons, e.Buttons).ConfigureAwait(false);
                buttons = e.Buttons;
            }
        }
    }

    /// <summary>
    /// Writes a big-endian 32-bit number to the client.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <param name="ct">Token to stop the operation.</param>
    /// <returns>A task that completes when the number is written.</returns>
    private async Task WriteUInt32Async(uint value, CancellationToken ct)
    {
        byte[] b = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(b, value);
        await _stream.WriteAsync(b, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes an RFB string: a 32-bit length and the UTF-8 bytes.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="ct">Token to stop the operation.</param>
    /// <returns>A task that completes when the string is written.</returns>
    private async Task WriteStringAsync(string text, CancellationToken ct)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        await WriteUInt32Async((uint)bytes.Length, ct).ConfigureAwait(false);
        await _stream.WriteAsync(bytes, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// One keyboard or pointer event from the client.
    /// </summary>
    /// <param name="IsKey">True for a key event, false for a pointer event.</param>
    /// <param name="VirtualKey">The virtual-key code (key events).</param>
    /// <param name="Down">True when the key is pushed (key events).</param>
    /// <param name="Buttons">The buttons that are down (pointer events).</param>
    /// <param name="X">The horizontal position (pointer events).</param>
    /// <param name="Y">The vertical position (pointer events).</param>
    private readonly record struct InputEvent(bool IsKey, int VirtualKey, bool Down, PointerButtons Buttons, int X, int Y)
    {
        /// <summary>
        /// Makes a key event.
        /// </summary>
        /// <param name="vk">The virtual-key code.</param>
        /// <param name="down">True when pushed.</param>
        /// <returns>The event.</returns>
        public static InputEvent Key(int vk, bool down) => new(true, vk, down, PointerButtons.None, 0, 0);

        /// <summary>
        /// Makes a pointer event.
        /// </summary>
        /// <param name="buttons">The buttons that are down.</param>
        /// <param name="x">The horizontal position.</param>
        /// <param name="y">The vertical position.</param>
        /// <returns>The event.</returns>
        public static InputEvent Pointer(PointerButtons buttons, int x, int y) => new(false, 0, false, buttons, x, y);
    }
}
