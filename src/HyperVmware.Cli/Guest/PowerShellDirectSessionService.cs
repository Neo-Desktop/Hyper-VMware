using System.Text;
using System.Text.Json;
using HyperVmware.Services;
using HyperVmware.Usb;
using HyperVmware.Usb.Guest;

namespace HyperVmware.Cli.Guest;

/// <summary>
/// Signs in to a Windows guest with PowerShell Direct (<c>New-PSSession -VMId</c>).
/// </summary>
/// <remarks>
/// <para>PowerShell Direct uses the VM bus, not the network. It works only when the Hyper-V host is this computer and
/// the guest is Windows 10, Windows Server 2016 or later.</para>
/// <para>The scripts are constant texts. All the values, with the password, go to the script as one line of Base64 JSON
/// on the standard input. Thus a value cannot change the script, the password is not in the command line of the process,
/// and the console code page cannot damage the text. The result comes back in the same form.</para>
/// </remarks>
public sealed class PowerShellDirectSessionService : IGuestSessionService
{
    /// <summary>The text before the result in the output of the script. Other output lines are ignored.</summary>
    internal const string ResultMarker = "HVRUN-RESULT:";

    /// <summary>
    /// The script around each operation: it reads the request, opens the session, runs the operation and writes the result.
    /// The operation uses $request and $session, and sets $result.
    /// </summary>
    private const string Frame = """
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'
        $result = @{}
        try {
            $text = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String((@($input) -join '').Trim()))
            $request = $text | ConvertFrom-Json
            $secret = (New-Object System.Net.NetworkCredential('', $request.Password)).SecurePassword
            $credential = New-Object System.Management.Automation.PSCredential($request.UserName, $secret)
            $session = New-PSSession -VMId $request.VmId -Credential $credential
            try {
        #OPERATION#
            } finally {
                Remove-PSSession -Session $session
            }
        } catch {
            $result = @{ Failure = [string]$_.Exception.Message }
        }
        $json = ConvertTo-Json -InputObject $result -Compress
        '#MARKER#' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($json))
        """;

    /// <summary>
    /// Runs a program. With Wait, the script reads both output streams at the same time, so that a full stream cannot stop
    /// the program. Without Wait, WMI starts the program, because a program that the session starts ends with the session.
    /// </summary>
    private const string RunOperation = """
        $answer = Invoke-Command -Session $session -ArgumentList $request.Path, $request.Arguments, $request.Wait -ScriptBlock {
            param($path, $arguments, $wait)
            $ErrorActionPreference = 'Stop'
            if (-not [System.IO.File]::Exists($path)) { throw "The program `"$path`" does not exist in the guest." }
            if (-not $wait) {
                $line = ('"' + $path + '" ' + $arguments).Trim()
                $started = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = $line }
                if ($started.ReturnValue -ne 0) { throw "The program did not start. Windows gave the error code $($started.ReturnValue)." }
                return [pscustomobject]@{ ExitCode = 0; Output = ''; Error = '' }
            }
            $info = New-Object System.Diagnostics.ProcessStartInfo($path, $arguments)
            $info.UseShellExecute = $false
            $info.CreateNoWindow = $true
            $info.RedirectStandardInput = $true
            $info.RedirectStandardOutput = $true
            $info.RedirectStandardError = $true
            $process = [System.Diagnostics.Process]::Start($info)
            $process.StandardInput.Close()
            $output = $process.StandardOutput.ReadToEndAsync()
            $errors = $process.StandardError.ReadToEndAsync()
            $process.WaitForExit()
            [pscustomobject]@{ ExitCode = $process.ExitCode; Output = $output.Result; Error = $errors.Result }
        }
        $result = @{ ExitCode = [int]$answer.ExitCode; Output = [string]$answer.Output; Error = [string]$answer.Error }
        """;

    /// <summary>Copies one file from the guest.</summary>
    private const string CopyOperation = """
        $exists = Invoke-Command -Session $session -ArgumentList $request.Source -ScriptBlock {
            param($path)
            [System.IO.File]::Exists($path)
        }
        if (-not $exists) { throw "The file `"$($request.Source)`" does not exist in the guest." }
        Copy-Item -FromSession $session -LiteralPath $request.Source -Destination $request.Target -Force
        """;

    /// <summary>The complete script that runs a program.</summary>
    internal static readonly string RunScript = BuildScript(RunOperation);

    /// <summary>The complete script that copies a file from the guest.</summary>
    internal static readonly string CopyScript = BuildScript(CopyOperation);

    private readonly HostConnection _connection;
    private readonly IProcessRunner _runner;
    private readonly string _powerShell;

    /// <summary>
    /// Makes the service for one host.
    /// </summary>
    /// <param name="connection">The host. The operations fail when it is not this computer.</param>
    /// <param name="runner">Runs Windows PowerShell.</param>
    /// <param name="powerShell">The Windows PowerShell program.</param>
    public PowerShellDirectSessionService(HostConnection connection, IProcessRunner runner, string powerShell = "powershell.exe")
    {
        _connection = connection;
        _runner = runner;
        _powerShell = powerShell;
    }

    /// <inheritdoc />
    public async Task<GuestProgramResult> RunProgramAsync(
        string vmId, GuestCredential credential, GuestProgram program, CancellationToken cancellationToken = default)
    {
        Answer answer = await InvokeAsync(
            RunScript,
            new
            {
                VmId = ServiceGuard.RequireGuid(vmId, "virtual machine"),
                credential.UserName,
                credential.Password,
                program.Path,
                Arguments = CommandLine.Join(program.Arguments),
                program.Wait,
            },
            cancellationToken);
        return new GuestProgramResult(answer.ExitCode, answer.Output ?? string.Empty, answer.Error ?? string.Empty);
    }

    /// <inheritdoc />
    public async Task CopyFromGuestAsync(
        string vmId, GuestCredential credential, string guestPath, string hostPath, CancellationToken cancellationToken = default)
    {
        // Copy to a temporary name first, so that a copy that fails does not damage an existing file.
        string temporary = $"{hostPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await InvokeAsync(
                CopyScript,
                new
                {
                    VmId = ServiceGuard.RequireGuid(vmId, "virtual machine"),
                    credential.UserName,
                    credential.Password,
                    Source = guestPath,
                    Target = temporary,
                },
                cancellationToken);
            File.Move(temporary, hostPath, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>
    /// Puts an operation in the common script.
    /// </summary>
    /// <param name="operation">The script text of the operation.</param>
    /// <returns>The complete script.</returns>
    private static string BuildScript(string operation) =>
        Frame.Replace("#OPERATION#", operation, StringComparison.Ordinal).Replace("#MARKER#", ResultMarker, StringComparison.Ordinal);

    /// <summary>
    /// Runs a script with a request and reads its result.
    /// </summary>
    /// <param name="script">The script.</param>
    /// <param name="request">The values for the script.</param>
    /// <param name="cancellationToken">Token to stop PowerShell.</param>
    /// <returns>The result.</returns>
    /// <exception cref="HyperVServiceException">The host is remote, PowerShell did not start or the script failed.</exception>
    private async Task<Answer> InvokeAsync(string script, object request, CancellationToken cancellationToken)
    {
        if (!_connection.IsLocal)
        {
            throw new HyperVServiceException(
                "This guest command works only for a virtual machine on this computer. Run hvrun on the Hyper-V host, without -h.");
        }

        string input = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(request)) + "\n";
        ProcessResult process;
        try
        {
            process = await _runner.RunAsync(
                _powerShell, PowerShellDirectAttacher.Arguments(script), input, cancellationToken: cancellationToken);
        }
        catch (UsbPassthroughException ex)
        {
            // The process runner is a part of the USB library and uses its exception type.
            throw new HyperVServiceException(ex.Message, ex);
        }

        Answer answer = ParseAnswer(process.Output)
            ?? throw new HyperVServiceException($"PowerShell gave no result (exit code {process.ExitCode}): {process.Message}");
        return answer.Failure is null
            ? answer
            : throw new HyperVServiceException($"The guest command failed: {answer.Failure}");
    }

    /// <summary>
    /// Finds and decodes the result line in the output of a script.
    /// </summary>
    /// <param name="output">The standard output of PowerShell.</param>
    /// <returns>The result, or null when the output has no result line.</returns>
    private static Answer? ParseAnswer(string output)
    {
        int start = output.LastIndexOf(ResultMarker, StringComparison.Ordinal);
        return start < 0
            ? null
            : JsonSerializer.Deserialize<Answer>(Convert.FromBase64String(output[(start + ResultMarker.Length)..].Trim()));
    }

    /// <summary>
    /// The result of a script.
    /// </summary>
    /// <param name="Failure">The error text, or null when the operation is done.</param>
    /// <param name="ExitCode">The exit code of the guest program.</param>
    /// <param name="Output">The standard output of the guest program.</param>
    /// <param name="Error">The standard error of the guest program.</param>
    private sealed record Answer(string? Failure, int ExitCode, string? Output, string? Error);
}
