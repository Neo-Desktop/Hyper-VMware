using System.IO.Pipelines;
using HyperVmware.Sharing;
using HyperVmware.Sharing.Protocol;

namespace HyperVmware.Sharing.Tests;

/// <summary>
/// A stream that reads from one pipe and writes to a different pipe. Two of them make a connection in memory.
/// </summary>
internal sealed class DuplexStream : Stream
{
    private readonly Stream _read;
    private readonly Stream _write;

    /// <summary>Makes one end of a connection.</summary>
    /// <param name="read">The stream to read from.</param>
    /// <param name="write">The stream to write to.</param>
    private DuplexStream(Stream read, Stream write)
    {
        _read = read;
        _write = write;
    }

    /// <summary>
    /// Makes a connected pair of streams.
    /// </summary>
    /// <returns>The host end and the guest end.</returns>
    public static (DuplexStream Host, DuplexStream Guest) CreatePair()
    {
        var toHost = new Pipe();
        var toGuest = new Pipe();
        return (new DuplexStream(toHost.Reader.AsStream(), toGuest.Writer.AsStream()),
                new DuplexStream(toGuest.Reader.AsStream(), toHost.Writer.AsStream()));
    }

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => true;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    /// <inheritdoc />
    public override void Flush() => _write.Flush();

    /// <inheritdoc />
    public override Task FlushAsync(CancellationToken cancellationToken) => _write.FlushAsync(cancellationToken);

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => _read.Read(buffer, offset, count);

    /// <inheritdoc />
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        _read.ReadAsync(buffer, cancellationToken);

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => _write.Write(buffer, offset, count);

    /// <inheritdoc />
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
        _write.WriteAsync(buffer, cancellationToken);

    /// <summary>Closes the write side, so the other end reads the end of the stream.</summary>
    /// <param name="disposing">True when called from Dispose.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _write.Dispose();
            _read.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>
/// A broker for tests. It keeps the settings in memory and records the calls.
/// </summary>
internal sealed class FakeBroker : IGuestBroker
{
    /// <summary>Makes a broker that knows one virtual machine.</summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="receiveFolder">The folder for received files.</param>
    public FakeBroker(Guid vmId, string receiveFolder)
    {
        VmId = vmId;
        ReceiveFolder = receiveFolder;
    }

    /// <summary>The known virtual machine.</summary>
    public Guid VmId { get; }

    /// <summary>The folder for received files.</summary>
    public string ReceiveFolder { get; }

    /// <summary>The settings that the broker gives.</summary>
    public VmSharingSettings Settings { get; set; } = VmSharingSettings.Default;

    /// <summary>The grant that the broker gives.</summary>
    public ShareGrant Grant { get; set; } = ShareGrant.None;

    /// <summary>The last hello data.</summary>
    public GuestAgentInfo? Hello { get; private set; }

    /// <summary>The received files.</summary>
    public List<(string Path, long Size)> Received { get; } = new();

    /// <inheritdoc />
    public long MaxReceiveBytes { get; set; } = 1024 * 1024;

    /// <inheritdoc />
    public string? GetVmName(Guid vmId) => vmId == VmId ? "Test VM" : null;

    /// <inheritdoc />
    public VmSharingSettings GetSettings(Guid vmId) => Settings;

    /// <inheritdoc />
    public ShareGrant GetShareGrant(Guid vmId) => Grant;

    /// <inheritdoc />
    public string GetReceiveFolder(Guid vmId) => ReceiveFolder;

    /// <inheritdoc />
    public void OnAgentHello(Guid vmId, GuestAgentInfo info) => Hello = info;

    /// <inheritdoc />
    public void OnFileReceived(Guid vmId, string hostPath, long size) => Received.Add((hostPath, size));
}

/// <summary>
/// A temporary folder that is deleted at the end of a test.
/// </summary>
internal sealed class TempFolder : IDisposable
{
    /// <summary>Makes the folder.</summary>
    public TempFolder()
    {
        Directory.CreateDirectory(Path);
    }

    /// <summary>The full path of the folder.</summary>
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hvmw-sharing-" + Guid.NewGuid().ToString("N"));

    /// <summary>
    /// Writes a file in the folder.
    /// </summary>
    /// <param name="relative">The relative path.</param>
    /// <param name="content">The text.</param>
    /// <returns>The full path.</returns>
    public string Write(string relative, string content)
    {
        string full = System.IO.Path.Combine(Path, relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }

    /// <summary>Deletes the folder.</summary>
    public void Dispose()
    {
        if (Directory.Exists(Path))
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}
