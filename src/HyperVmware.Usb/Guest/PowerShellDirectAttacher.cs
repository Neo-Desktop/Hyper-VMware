using System.Text;

namespace HyperVmware.Usb.Guest;

/// <summary>
/// Attaches a device in a Windows guest with PowerShell Direct (<c>Invoke-Command -VMId</c>).
/// </summary>
/// <remarks>
/// <para>PowerShell Direct uses the VM bus, not the network. It works only when the Hyper-V host is this computer,
/// and the guest is Windows 10, Windows Server 2016 or later. The user must be an administrator or a member of the
/// "Hyper-V Administrators" group, and must give a guest account.</para>
/// <para>The script goes in <c>-EncodedCommand</c>. The user name and the password go through the standard input,
/// so that they are not in the command line of the process.</para>
/// </remarks>
public sealed class PowerShellDirectAttacher : IGuestUsbAttacher
{
    /// <summary>The exit code that the script gives when usbip-win2 is not installed in the guest.</summary>
    public const int ClientMissingExitCode = 9009;

    private readonly IProcessRunner _runner;
    private readonly string _powerShell;

    /// <summary>
    /// Makes the attacher.
    /// </summary>
    /// <param name="runner">Runs Windows PowerShell.</param>
    /// <param name="powerShell">The Windows PowerShell program. The default is "powershell.exe".</param>
    public PowerShellDirectAttacher(IProcessRunner runner, string powerShell = "powershell.exe")
    {
        _runner = runner;
        _powerShell = powerShell;
    }

    /// <inheritdoc />
    public string Name => "PowerShell Direct";

    /// <inheritdoc />
    public bool NeedsCredential => true;

    /// <inheritdoc />
    public bool Supports(GuestOs os, bool hostIsLocal) => os == GuestOs.Windows && hostIsLocal;

    /// <summary>
    /// Makes the PowerShell script for one attach.
    /// </summary>
    /// <param name="request">The attach data. The credential is not used: the script reads it from the standard input.</param>
    /// <returns>The script text.</returns>
    /// <exception cref="ArgumentException">The VM ID or the bus ID is not valid.</exception>
    public static string BuildScript(GuestAttachRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Guid.TryParse(request.VmId, out Guid vmId))
        {
            throw new ArgumentException($"\"{request.VmId}\" is not a virtual machine GUID.", nameof(request));
        }

        UsbBusId.Validate(request.BusId);

        // All values are validated: a GUID, an IP address and a bus ID. They cannot close the quotes.
        return $$"""
            $ErrorActionPreference = 'Stop'
            $lines = @($input)
            if ($lines.Count -lt 2) { [Console]::Error.Write('The guest account was not given.'); exit 2 }
            $secret = ConvertTo-SecureString -String $lines[1] -AsPlainText -Force
            $credential = New-Object System.Management.Automation.PSCredential($lines[0], $secret)
            try {
                $result = Invoke-Command -VMId '{{vmId:D}}' -Credential $credential -ScriptBlock {
                    param($server, $busId)
                    $exe = (Get-Command usbip.exe -ErrorAction SilentlyContinue).Source
                    if (-not $exe) { $exe = Join-Path $env:ProgramFiles 'USBip\usbip.exe' }
                    if (-not (Test-Path -LiteralPath $exe)) {
                        return [pscustomobject]@{ Code = {{ClientMissingExitCode}}; Text = 'usbip-win2 is not installed in the guest.' }
                    }
                    $text = & $exe attach -r $server -b $busId 2>&1 | Out-String
                    [pscustomobject]@{ Code = $LASTEXITCODE; Text = $text }
                } -ArgumentList '{{request.Server}}', '{{request.BusId}}'
            } catch {
                [Console]::Error.Write($_.Exception.Message)
                exit 1
            }
            if ($result.Text) { [Console]::Out.Write($result.Text) }
            exit [int]$result.Code
            """;
    }

    /// <summary>
    /// Encodes a script for the <c>-EncodedCommand</c> option: UTF-16LE bytes in Base64.
    /// </summary>
    /// <param name="script">The script text.</param>
    /// <returns>The encoded text.</returns>
    public static string Encode(string script) => Convert.ToBase64String(Encoding.Unicode.GetBytes(script));

    /// <summary>
    /// Makes the PowerShell arguments that run a script without a profile and without prompts.
    /// </summary>
    /// <param name="script">The script text.</param>
    /// <returns>The arguments.</returns>
    public static string[] Arguments(string script) =>
        ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand", Encode(script)];

    /// <inheritdoc />
    public async Task AttachAsync(GuestAttachRequest request, CancellationToken cancellationToken = default)
    {
        GuestCredential credential = request.Credential
            ?? throw new UsbPassthroughException("PowerShell Direct needs a guest user name and password.");
        if (credential.UserName.Length == 0 || credential.UserName.Contains('\n') || credential.Password.Contains('\n'))
        {
            throw new UsbPassthroughException("The guest user name must not be empty, and the account data must not have line breaks.");
        }

        string input = credential.UserName + "\n" + credential.Password + "\n";
        ProcessResult result = await _runner.RunAsync(_powerShell, Arguments(BuildScript(request)), input, cancellationToken: cancellationToken).ConfigureAwait(false);

        if (result.ExitCode == ClientMissingExitCode)
        {
            throw new UsbPassthroughException($"usbip-win2 is not installed in the guest. {UsbGuestClient.Windows.InstallHint}");
        }

        if (!result.Succeeded)
        {
            throw new UsbPassthroughException($"The attach in the guest failed (exit code {result.ExitCode}): {result.Message}");
        }
    }
}
