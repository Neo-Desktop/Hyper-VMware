namespace HyperVmware.Conversion.Disks;

/// <summary>
/// A read-only, seekable view of one part of a stream. An OVA package uses it to give each file in the tar archive
/// as a stream without a copy.
/// </summary>
public sealed class StreamWindow : Stream
{
    private readonly Stream _parent;
    private readonly long _start;
    private readonly long _length;
    private readonly bool _ownsParent;
    private long _position;

    /// <summary>
    /// Makes the view.
    /// </summary>
    /// <param name="parent">The seekable parent stream.</param>
    /// <param name="start">The offset of the part in the parent.</param>
    /// <param name="length">The length of the part.</param>
    /// <param name="ownsParent">True to dispose the parent with the view.</param>
    public StreamWindow(Stream parent, long start, long length, bool ownsParent)
    {
        if (!parent.CanSeek || !parent.CanRead)
        {
            throw new ArgumentException("The parent stream must be readable and seekable.", nameof(parent));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        _parent = parent;
        _start = start;
        _length = length;
        _ownsParent = ownsParent;
    }

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => true;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => _length;

    /// <inheritdoc />
    public override long Position
    {
        get => _position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        long left = _length - _position;
        if (left <= 0 || buffer.Length == 0)
        {
            return 0;
        }

        if (buffer.Length > left)
        {
            buffer = buffer[..(int)left];
        }

        _parent.Position = _start + _position;
        int read = _parent.Read(buffer);
        _position += read;
        return read;
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            _ => _length + offset,
        };
        return _position;
    }

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing && _ownsParent)
        {
            _parent.Dispose();
        }

        base.Dispose(disposing);
    }
}
