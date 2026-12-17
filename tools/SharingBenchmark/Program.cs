using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using HyperVmware.Sharing;
using HyperVmware.Sharing.Protocol;

// Synthetic benchmarks for the host-guest transfer path.
// Usage: dotnet run -c Release --project tools/SharingBenchmark [--mib N]
// The results are only for comparison on one computer. Loopback TCP stands in for the Hyper-V socket.

int mib = args.Length == 2 && args[0] == "--mib" ? int.Parse(args[1]) : 512;
string root = Path.Combine(Path.GetTempPath(), "hvmw-bench-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    Console.WriteLine($"Transfer of one {mib} MiB file, guest to host, through GuestSession over loopback TCP:");
    foreach (int block in new[] { 16 * 1024, 64 * 1024, 128 * 1024, 1024 * 1024 })
    {
        double seconds = await Benchmarks.PutAsync(root, mib, block);
        Console.WriteLine($"  guest block {block / 1024,5} KiB: {mib / seconds,8:F0} MiB/s");
    }

    Console.WriteLine();
    Console.WriteLine("Small files: 2000 files of 4 KiB, one connection:");
    double small = await Benchmarks.ManySmallAsync(root, 2000, 4096);
    Console.WriteLine($"  {2000 / small,8:F0} files/s");

    Console.WriteLine();
    Console.WriteLine("Request line parsing (FrameStream.ReadMessageAsync), 200000 lines from memory:");
    Console.WriteLine($"  {200_000 / await Benchmarks.ParseLinesAsync(200_000):F0} lines/s");

    Console.WriteLine();
    Console.WriteLine("Drop planning (DropPlanner.Plan) of a folder tree with 5000 files:");
    Console.WriteLine($"  {Benchmarks.Plan(root, 5000) * 1000:F1} ms");

    Console.WriteLine();
    Console.WriteLine("Path rules (ReceivedFileWriter.SanitizePath), 1000000 paths:");
    Console.WriteLine($"  {1_000_000 / Benchmarks.Sanitize(1_000_000) / 1e6:F2} M paths/s");
}
finally
{
    Directory.Delete(root, recursive: true);
}

/// <summary>The benchmark cases.</summary>
internal static class Benchmarks
{
    /// <summary>Sends one file through a host session and gives the seconds.</summary>
    /// <param name="root">The work folder.</param>
    /// <param name="mib">The file size in MiB.</param>
    /// <param name="block">The block size that the guest writes.</param>
    /// <returns>The seconds from the request to the final response.</returns>
    public static async Task<double> PutAsync(string root, int mib, int block)
    {
        string receive = Path.Combine(root, "put-" + block);
        long size = mib * 1024L * 1024;
        await using var host = await HostPair.StartAsync(receive);
        var stopwatch = Stopwatch.StartNew();
        await host.SendAsync($"{{\"op\":\"put\",\"path\":\"big.bin\",\"size\":{size}}}");
        await host.ReadLineAsync();
        byte[] data = new byte[block];
        Random.Shared.NextBytes(data);
        for (long sent = 0; sent < size; sent += block)
        {
            await host.Stream.WriteAsync(data.AsMemory(0, (int)Math.Min(block, size - sent)));
        }

        await host.ReadLineAsync();
        double seconds = stopwatch.Elapsed.TotalSeconds;
        Directory.Delete(receive, recursive: true);
        return seconds;
    }

    /// <summary>Sends many small files on one connection and gives the seconds.</summary>
    /// <param name="root">The work folder.</param>
    /// <param name="count">The number of files.</param>
    /// <param name="size">The size of each file.</param>
    /// <returns>The seconds.</returns>
    public static async Task<double> ManySmallAsync(string root, int count, int size)
    {
        string receive = Path.Combine(root, "small");
        await using var host = await HostPair.StartAsync(receive);
        byte[] data = new byte[size];
        var stopwatch = Stopwatch.StartNew();
        for (int i = 0; i < count; i++)
        {
            await host.SendAsync($"{{\"op\":\"put\",\"path\":\"many/f{i}.txt\",\"size\":{size}}}");
            await host.ReadLineAsync();
            await host.Stream.WriteAsync(data);
            await host.ReadLineAsync();
        }

        return stopwatch.Elapsed.TotalSeconds;
    }

    /// <summary>Parses request lines from a memory stream and gives the seconds.</summary>
    /// <param name="count">The number of lines.</param>
    /// <returns>The seconds.</returns>
    public static async Task<double> ParseLinesAsync(int count)
    {
        var text = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            text.Append("{\"op\":\"put\",\"path\":\"folder/sub/file").Append(i).Append(".txt\",\"size\":12345}\n");
        }

        await using var frames = new FrameStream(new MemoryStream(Encoding.UTF8.GetBytes(text.ToString())));
        var stopwatch = Stopwatch.StartNew();
        while (await frames.ReadMessageAsync(AgentJsonContext.Default.AgentRequest) is not null)
        {
        }

        return stopwatch.Elapsed.TotalSeconds;
    }

    /// <summary>Makes a folder tree and plans a drop of it. Gives the seconds of the plan.</summary>
    /// <param name="root">The work folder.</param>
    /// <param name="files">The number of files.</param>
    /// <returns>The seconds.</returns>
    public static double Plan(string root, int files)
    {
        string tree = Path.Combine(root, "tree");
        for (int i = 0; i < files; i++)
        {
            string folder = Path.Combine(tree, $"d{i % 50}", $"e{i % 7}");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, $"f{i}.dat"), new byte[16]);
        }

        DropPlanner.Plan(new[] { tree }, @"C:\Users\Public\Desktop", GuestPathStyle.Windows);
        var stopwatch = Stopwatch.StartNew();
        IReadOnlyList<FileCopyItem> plan = DropPlanner.Plan(new[] { tree }, @"C:\Users\Public\Desktop", GuestPathStyle.Windows);
        double seconds = stopwatch.Elapsed.TotalSeconds;
        if (plan.Count != files)
        {
            throw new InvalidOperationException("The plan has the wrong number of files.");
        }

        return seconds;
    }

    /// <summary>Runs the path rules on typical paths and gives the seconds.</summary>
    /// <param name="count">The number of paths.</param>
    /// <returns>The seconds.</returns>
    public static double Sanitize(int count)
    {
        string[] samples = { "report.docx", "photos/2024/IMG_0001.JPG", "src/app/what?.cs", "CON.txt", "a/b/c/d/e/f.txt" };
        var stopwatch = Stopwatch.StartNew();
        int parts = 0;
        for (int i = 0; i < count; i++)
        {
            parts += ReceivedFileWriter.SanitizePath(samples[i % samples.Length]).Count;
        }

        return parts > 0 ? stopwatch.Elapsed.TotalSeconds : double.NaN;
    }
}

/// <summary>A host session on loopback TCP with the guest end of the connection.</summary>
internal sealed class HostPair : IAsyncDisposable
{
    private static readonly Guid VmId = Guid.NewGuid();
    private readonly TcpListener _listener;
    private readonly TcpClient _client;
    private readonly Task _session;
    private readonly StreamReader _reader;

    private HostPair(TcpListener listener, TcpClient client, Task session)
    {
        _listener = listener;
        _client = client;
        _session = session;
        Stream = client.GetStream();
        _reader = new StreamReader(Stream, Encoding.UTF8, false, 1, leaveOpen: true);
    }

    /// <summary>The guest end.</summary>
    public NetworkStream Stream { get; }

    /// <summary>Starts a listener and a session, connects, and sends hello.</summary>
    /// <param name="receiveFolder">The folder for received files.</param>
    /// <returns>The pair.</returns>
    public static async Task<HostPair> StartAsync(string receiveFolder)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var broker = new BenchBroker(VmId, receiveFolder);
        Task session = Task.Run(async () =>
        {
            using TcpClient accepted = await listener.AcceptTcpClientAsync();
            await new GuestSession(VmId, broker).RunAsync(accepted.GetStream());
        });
        var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
        var pair = new HostPair(listener, client, session);
        await pair.SendAsync("{\"op\":\"hello\",\"version\":1,\"os\":\"linux\"}");
        await pair.ReadLineAsync();
        return pair;
    }

    /// <summary>Sends one line.</summary>
    /// <param name="line">The JSON line.</param>
    /// <returns>A task.</returns>
    public async Task SendAsync(string line) => await Stream.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"));

    /// <summary>Reads one response line and fails on an error response.</summary>
    /// <returns>The line.</returns>
    public async Task<string> ReadLineAsync()
    {
        string line = await _reader.ReadLineAsync() ?? throw new EndOfStreamException();
        return line.Contains("\"ok\":true", StringComparison.Ordinal) ? line : throw new InvalidOperationException(line);
    }

    /// <summary>Closes the connection and waits for the session.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _session;
        _listener.Stop();
    }

    /// <summary>A broker that accepts all files.</summary>
    /// <param name="vmId">The virtual machine.</param>
    /// <param name="folder">The receive folder.</param>
    private sealed class BenchBroker(Guid vmId, string folder) : IGuestBroker
    {
        /// <inheritdoc />
        public long MaxReceiveBytes => long.MaxValue;

        /// <inheritdoc />
        public string? GetVmName(Guid id) => id == vmId ? "Bench" : null;

        /// <inheritdoc />
        public VmSharingSettings GetSettings(Guid id) => VmSharingSettings.Default;

        /// <inheritdoc />
        public ShareGrant GetShareGrant(Guid id) => ShareGrant.None;

        /// <inheritdoc />
        public string GetReceiveFolder(Guid id) => folder;

        /// <inheritdoc />
        public void OnAgentHello(Guid id, GuestAgentInfo info)
        {
        }

        /// <inheritdoc />
        public void OnFileReceived(Guid id, string hostPath, long size)
        {
        }
    }
}
