namespace HyperVmware.Usb;

/// <summary>
/// Shares USB devices with usbipd-win (https://github.com/dorssel/usbipd-win), the USB/IP server for Windows.
/// </summary>
/// <remarks>
/// <para>usbipd-win has the GPL-3.0 license. The application does not include it and does not link it.
/// It only starts the separate <c>usbipd.exe</c> program that the user installs. Install it with
/// <c>winget install --exact dorssel.usbipd-win</c>.</para>
/// <para>The service uses these commands: <c>usbipd --version</c>, <c>usbipd state</c> (JSON),
/// <c>usbipd bind --busid X [--force]</c>, <c>usbipd unbind --busid X</c> and <c>usbipd detach --busid X</c>.
/// The last three need administrator permission. When the application does not run as administrator,
/// the service starts them elevated, and Windows shows a User Account Control prompt.</para>
/// </remarks>
public sealed class UsbipdHostService : UsbHostServiceBase
{
    /// <summary>The command that installs usbipd-win.</summary>
    public const string InstallCommand = "winget install --exact dorssel.usbipd-win";

    /// <summary>The web page of usbipd-win.</summary>
    public const string ProjectUrl = "https://github.com/dorssel/usbipd-win";

    /// <summary>The oldest usbipd-win version that has all the commands that the service uses.</summary>
    public static readonly Version MinimumVersion = new(4, 0);

    private readonly IProcessRunner _runner;
    private readonly Func<string?> _locate;
    private readonly bool _isElevated;

    /// <summary>
    /// Makes the service.
    /// </summary>
    /// <param name="runner">Runs usbipd.exe.</param>
    /// <param name="isElevated">True when the application runs as administrator. Then the service does not ask for elevation.</param>
    /// <param name="locate">Finds usbipd.exe. Null to use <see cref="FindExecutable"/>.</param>
    public UsbipdHostService(IProcessRunner runner, bool isElevated, Func<string?>? locate = null)
    {
        _runner = runner;
        _isElevated = isElevated;
        _locate = locate ?? FindExecutable;
    }

    /// <summary>
    /// Finds usbipd.exe in the install folder of usbipd-win or in the PATH.
    /// </summary>
    /// <returns>The full path, or null when usbipd-win is not installed.</returns>
    public static string? FindExecutable()
    {
        // The installer puts usbipd.exe in the 64-bit Program Files folder and adds that folder to the PATH.
        string? programFiles = Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetEnvironmentVariable("ProgramFiles");
        if (!string.IsNullOrEmpty(programFiles))
        {
            string candidate = Path.Combine(programFiles, "usbipd-win", "usbipd.exe");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        string? path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        foreach (string folder in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string candidate = Path.Combine(folder, "usbipd.exe");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>
    /// Reads the version number from the output of <c>usbipd --version</c>, for example "5.3.0" or "5.3.0+42.Branch.master.Sha.abc".
    /// </summary>
    /// <param name="output">The command output.</param>
    /// <returns>The version, or null when the output has no version number.</returns>
    public static Version? ParseVersion(string output)
    {
        ReadOnlySpan<char> text = output.AsSpan().Trim();
        int end = text.IndexOfAny("+- \r\n");
        if (end >= 0)
        {
            text = text[..end];
        }

        return Version.TryParse(text, out Version? version) ? version : null;
    }

    /// <inheritdoc />
    public override async Task<UsbHostStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        string? exe = _locate();
        if (exe is null)
        {
            return new UsbHostStatus(false, null,
                $"USB passthrough needs usbipd-win on this computer. Install it with \"{InstallCommand}\", then open this window again.");
        }

        ProcessResult result = await _runner.RunAsync(exe, ["--version"], cancellationToken: cancellationToken).ConfigureAwait(false);
        Version? version = result.Succeeded ? ParseVersion(result.Output) : null;
        if (version is null)
        {
            return new UsbHostStatus(true, null, $"Cannot read the usbipd-win version: {result.Message}");
        }

        string? message = version < MinimumVersion
            ? $"usbipd-win {version} is too old. Version {MinimumVersion} or later is necessary. Update it with \"winget upgrade --exact dorssel.usbipd-win\"."
            : null;
        return new UsbHostStatus(true, version.ToString(3), message);
    }

    /// <inheritdoc />
    protected override async Task<IReadOnlyList<UsbDevice>> ReadDevicesAsync(CancellationToken cancellationToken)
    {
        ProcessResult result = await _runner.RunAsync(RequireExecutable(), ["state"], cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            throw new UsbPassthroughException($"\"usbipd state\" failed with exit code {result.ExitCode}: {result.Message}");
        }

        return UsbipdStateParser.Parse(result.Output);
    }

    /// <inheritdoc />
    protected override Task ShareCoreAsync(string busId, bool force, CancellationToken cancellationToken) =>
        RunAdminAsync(force ? ["bind", "--busid", busId, "--force"] : ["bind", "--busid", busId], cancellationToken);

    /// <inheritdoc />
    protected override Task UnshareCoreAsync(string busId, CancellationToken cancellationToken) =>
        RunAdminAsync(["unbind", "--busid", busId], cancellationToken);

    /// <inheritdoc />
    protected override Task DetachCoreAsync(string busId, CancellationToken cancellationToken) =>
        RunAdminAsync(["detach", "--busid", busId], cancellationToken);

    /// <summary>
    /// Runs a usbipd command that needs administrator permission, and checks the exit code.
    /// </summary>
    /// <param name="arguments">The command arguments.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes at the end of the command.</returns>
    /// <exception cref="UsbPassthroughException">The command failed.</exception>
    private async Task RunAdminAsync(string[] arguments, CancellationToken cancellationToken)
    {
        ProcessResult result = await _runner.RunAsync(RequireExecutable(), arguments, elevate: !_isElevated, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        if (!result.Succeeded)
        {
            string detail = result.Message.Length > 0 ? $": {result.Message}" : ".";
            throw new UsbPassthroughException($"\"usbipd {string.Join(' ', arguments)}\" failed with exit code {result.ExitCode}{detail}");
        }
    }

    /// <summary>
    /// Finds usbipd.exe and stops the operation when it is not installed.
    /// </summary>
    /// <returns>The path of usbipd.exe.</returns>
    /// <exception cref="UsbPassthroughException">usbipd-win is not installed.</exception>
    private string RequireExecutable() =>
        _locate() ?? throw new UsbPassthroughException($"usbipd-win is not installed. Install it with \"{InstallCommand}\".");
}
