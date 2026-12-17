using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using HyperVmware.Sharing.Protocol;

namespace HyperVmware.Sharing.Tests;

/// <summary>
/// Runs the real guest agents against the host session over TCP. The agents connect over TCP
/// when the environment variable HVM_AGENT_TCP is set. Thus, the test checks the protocol of
/// both sides without Hyper-V.
/// </summary>
/// <remarks>
/// The Linux agent (Python) runs on Linux and macOS. The Windows agent (Windows PowerShell) runs on Windows.
/// In CI (the CI environment variable is set), a missing interpreter is an error, so the test cannot pass without running.
/// </remarks>
public sealed class AgentInteropTests : IDisposable
{
    private static readonly Guid VmId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private readonly TempFolder _received = new();
    private readonly TempFolder _source = new();
    private readonly FakeBroker _broker;

    /// <summary>Makes the broker with a shared folder grant.</summary>
    public AgentInteropTests()
    {
        _broker = new FakeBroker(VmId, _received.Path)
        {
            Grant = new ShareGrant("HOST", "hvm_1111111122223333", "pw", new[] { "127.0.0.1" },
                new[] { new GrantedShare("Projects", "HVM-11111111-Projects$", true) }),
        };
    }

    /// <summary>Deletes the temporary folders.</summary>
    public void Dispose()
    {
        _received.Dispose();
        _source.Dispose();
    }

    /// <summary>The Linux agent sends a file and a folder, and shows the status.</summary>
    [Fact]
    public async Task LinuxAgent_SendAndStatus()
    {
        if (OperatingSystem.IsWindows() || FindOnPath("python3") is not { } python)
        {
            Assert.False(!OperatingSystem.IsWindows() && IsCi, "python3 is necessary for this test in CI.");
            return;
        }

        string agent = Path.Combine(FindRepoRoot(), "guest-additions", "linux", "agent", "hyper-vmware-agent.py");
        string file = _source.Write("note.txt", "from linux");
        _source.Write("dir/sub/deep.bin", new string('x', 300_000));

        var (code, output) = await RunAgentAsync(python, new[] { agent, "send", file, Path.Combine(_source.Path, "dir") });
        Assert.True(code == 0, output);
        Assert.Equal("from linux", File.ReadAllText(Path.Combine(_received.Path, "note.txt")));
        Assert.Equal(300_000, new FileInfo(Path.Combine(_received.Path, "dir", "sub", "deep.bin")).Length);
        Assert.Equal("linux", _broker.Hello?.Os);

        (code, output) = await RunAgentAsync(python, new[] { agent, "status" });
        Assert.True(code == 0, output);
        Assert.Contains("/mnt/hgfs/Projects (read-only)", output);
    }

    /// <summary>The Windows agent sends a file and a folder.</summary>
    [Fact]
    public async Task WindowsAgent_Send()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string agent = Path.Combine(FindRepoRoot(), "guest-additions", "windows", "agent", "HyperVmwareAgent.ps1");
        string file = _source.Write("note.txt", "from windows");
        _source.Write("dir/sub/deep.bin", new string('y', 300_000));

        var (code, output) = await RunAgentAsync("powershell.exe", new[]
        {
            "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", agent, "-Send", file, Path.Combine(_source.Path, "dir"),
        });
        Assert.True(code == 0, output);
        Assert.Equal("from windows", File.ReadAllText(Path.Combine(_received.Path, "note.txt")));
        Assert.Equal(300_000, new FileInfo(Path.Combine(_received.Path, "dir", "sub", "deep.bin")).Length);
        Assert.True(_broker.Hello?.IsWindows);
    }

    /// <summary>True when the tests run in CI.</summary>
    private static bool IsCi => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI"));

    /// <summary>
    /// Starts a TCP listener that runs one host session for each connection, then runs the agent.
    /// </summary>
    /// <param name="fileName">The program.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The exit code and the output of the agent.</returns>
    private async Task<(int Code, string Output)> RunAgentAsync(string fileName, IEnumerable<string> arguments)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var stop = new CancellationTokenSource();
        Task server = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                using TcpClient client = await listener.AcceptTcpClientAsync(stop.Token);
                await using NetworkStream stream = client.GetStream();
                await new GuestSession(VmId, _broker).RunAsync(stream, stop.Token);
            }
        });

        var start = new ProcessStartInfo(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            Environment = { ["HVM_AGENT_TCP"] = $"127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}" },
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
        stop.Cancel();
        listener.Stop();
        try
        {
            await server;
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
        {
        }

        return (process.ExitCode, await stdout + await stderr);
    }

    /// <summary>Finds a program on the PATH.</summary>
    /// <param name="name">The program name.</param>
    /// <returns>The full path, or null.</returns>
    private static string? FindOnPath(string name) =>
        (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(d => Path.Combine(d, name))
            .FirstOrDefault(File.Exists);

    /// <summary>Finds the repository root: the first parent folder with a guest-additions folder.</summary>
    /// <returns>The full path.</returns>
    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "guest-additions")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("The guest-additions folder is not found.");
    }
}
