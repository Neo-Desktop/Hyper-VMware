using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace HyperVmware.Sharing.Protocol;

/// <summary>
/// Reads and writes the frames of the guest agent protocol on a stream: JSON lines and raw file data.
/// </summary>
/// <remarks>
/// A request line can be followed by raw bytes. Thus, the reader keeps its own buffer and gives the
/// bytes after a line to <see cref="CopyBytesToAsync"/>. A <see cref="StreamReader"/> cannot do this,
/// because it reads ahead. The reader reads in blocks of <see cref="BufferSize"/> bytes, not one byte at a time.
/// </remarks>
public sealed class FrameStream : IAsyncDisposable
{
    /// <summary>The longest JSON line. A longer line is an error, so a guest cannot fill the memory of the host.</summary>
    public const int MaxLineLength = 64 * 1024;

    /// <summary>The size of the read buffer and the copy buffer.</summary>
    public const int BufferSize = 128 * 1024;

    private readonly Stream _stream;
    private readonly bool _leaveOpen;
    private readonly byte[] _buffer;
    private int _start;
    private int _end;

    /// <summary>
    /// Makes a frame stream.
    /// </summary>
    /// <param name="stream">The connected stream, for example a <see cref="System.Net.Sockets.NetworkStream"/>.</param>
    /// <param name="leaveOpen">True to keep the stream open when this object is disposed.</param>
    public FrameStream(Stream stream, bool leaveOpen = false)
    {
        _stream = stream;
        _leaveOpen = leaveOpen;
        _buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
    }

    /// <summary>
    /// Reads one JSON line and changes it to an object.
    /// </summary>
    /// <typeparam name="T">The message type.</typeparam>
    /// <param name="typeInfo">The source-generated type information.</param>
    /// <param name="cancellationToken">Token to stop the read.</param>
    /// <returns>The message, or null when the stream ended before a new line started.</returns>
    /// <exception cref="InvalidDataException">The line is too long, the stream ended in a line, or the JSON is not correct.</exception>
    public async ValueTask<T?> ReadMessageAsync<T>(JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken = default)
        where T : class
    {
        ReadOnlyMemory<byte>? line = await ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (line is null)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(line.Value.Span, typeInfo)
                ?? throw new InvalidDataException("The message is empty.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("The message is not valid JSON.", ex);
        }
    }

    /// <summary>
    /// Writes an object as one JSON line and flushes the stream.
    /// </summary>
    /// <typeparam name="T">The message type.</typeparam>
    /// <param name="message">The message.</param>
    /// <param name="typeInfo">The source-generated type information.</param>
    /// <param name="cancellationToken">Token to stop the write.</param>
    /// <returns>A task that completes when the line is sent.</returns>
    public async ValueTask WriteMessageAsync<T>(T message, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken = default)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(message, typeInfo);
        byte[] line = new byte[json.Length + 1];
        json.CopyTo(line, 0);
        line[^1] = (byte)'\n';
        await _stream.WriteAsync(line, cancellationToken).ConfigureAwait(false);
        await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Copies an exact number of raw bytes from the stream to a destination. The bytes that are already in the buffer go first.
    /// </summary>
    /// <param name="destination">The destination, for example a file.</param>
    /// <param name="count">The number of bytes.</param>
    /// <param name="cancellationToken">Token to stop the copy.</param>
    /// <returns>A task that completes when all bytes are copied.</returns>
    /// <exception cref="EndOfStreamException">The stream ended before all bytes came.</exception>
    public async Task CopyBytesToAsync(Stream destination, long count, CancellationToken cancellationToken = default)
    {
        long remaining = count;
        while (remaining > 0)
        {
            if (_start == _end)
            {
                _start = 0;
                _end = await _stream.ReadAsync(_buffer.AsMemory(0, BufferSize), cancellationToken).ConfigureAwait(false);
                if (_end == 0)
                {
                    throw new EndOfStreamException($"The stream ended {remaining} bytes before the end of the file.");
                }
            }

            int chunk = (int)Math.Min(remaining, _end - _start);
            await destination.WriteAsync(_buffer.AsMemory(_start, chunk), cancellationToken).ConfigureAwait(false);
            _start += chunk;
            remaining -= chunk;
        }
    }

    /// <summary>
    /// Writes an exact number of raw bytes from a source to the stream.
    /// </summary>
    /// <param name="source">The source, for example a file.</param>
    /// <param name="count">The number of bytes.</param>
    /// <param name="cancellationToken">Token to stop the copy.</param>
    /// <returns>A task that completes when all bytes are sent.</returns>
    /// <exception cref="EndOfStreamException">The source ended before all bytes were read.</exception>
    public async Task WriteBytesFromAsync(Stream source, long count, CancellationToken cancellationToken = default)
    {
        byte[] block = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            long remaining = count;
            while (remaining > 0)
            {
                int read = await source.ReadAsync(block.AsMemory(0, (int)Math.Min(BufferSize, remaining)), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    throw new EndOfStreamException("The source file became shorter during the copy.");
                }

                await _stream.WriteAsync(block.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                remaining -= read;
            }

            await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(block);
        }
    }

    /// <summary>
    /// Reads bytes up to the next '\n'. A '\r' before the '\n' is removed.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the read.</param>
    /// <returns>The line without the line end, or null at the end of the stream before a new line.</returns>
    /// <exception cref="InvalidDataException">The line is too long, or the stream ended in a line.</exception>
    private async ValueTask<ReadOnlyMemory<byte>?> ReadLineAsync(CancellationToken cancellationToken)
    {
        int scanned = 0;
        while (true)
        {
            int index = Array.IndexOf(_buffer, (byte)'\n', _start + scanned, _end - _start - scanned);
            if (index >= 0)
            {
                int length = index - _start;
                if (length > 0 && _buffer[index - 1] == (byte)'\r')
                {
                    length--;
                }

                var line = new ReadOnlyMemory<byte>(_buffer.AsSpan(_start, length).ToArray());
                _start = index + 1;
                return line;
            }

            scanned = _end - _start;
            if (scanned >= MaxLineLength)
            {
                throw new InvalidDataException($"A message is longer than {MaxLineLength} bytes.");
            }

            // Move the partial line to the start of the buffer, then read more.
            if (_start > 0)
            {
                Buffer.BlockCopy(_buffer, _start, _buffer, 0, scanned);
                _start = 0;
                _end = scanned;
            }

            int read = await _stream.ReadAsync(_buffer.AsMemory(_end, BufferSize - _end), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                if (scanned == 0)
                {
                    return null;
                }

                throw new InvalidDataException("The stream ended in the middle of a message.");
            }

            _end += read;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        ArrayPool<byte>.Shared.Return(_buffer);
        if (!_leaveOpen)
        {
            await _stream.DisposeAsync().ConfigureAwait(false);
        }
    }
}
