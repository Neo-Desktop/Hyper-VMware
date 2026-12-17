using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HyperVmware.Sharing;

namespace HyperVmware.Services;

/// <summary>
/// The shared folders service for a Hyper-V host on this computer. The guest mounts the folders over SMB.
/// </summary>
/// <remarks>
/// <para>The account passwords are in %LOCALAPPDATA%\Hyper-VMware\sharing-credentials.json, protected
/// with DPAPI for the current user. The file also keeps the folders that the host objects match.</para>
/// <para>Changes to accounts, shares and permissions need administrator rights. When the application
/// does not run as administrator, it starts itself as administrator for the change. Windows asks the user to agree.</para>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class LocalSharedFoldersService : SharedFoldersServiceBase
{
    /// <summary>The Windows error code when the user cancels the administrator prompt.</summary>
    private const int ErrorCancelled = 1223;

    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Hyper-VMware shared folders");

    private readonly string _directory;
    private readonly string _credentialsPath;
    private readonly object _lock = new();
    private Dictionary<Guid, CredentialEntry>? _credentials;

    /// <summary>
    /// Makes the service. The settings are in %LOCALAPPDATA%\Hyper-VMware.
    /// </summary>
    public LocalSharedFoldersService()
        : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hyper-VMware"))
    {
    }

    /// <summary>
    /// Makes the service with a settings folder.
    /// </summary>
    /// <param name="directory">The settings folder.</param>
    public LocalSharedFoldersService(string directory)
        : base(new SharingSettingsStore(directory, "localhost"))
    {
        _directory = directory;
        _credentialsPath = Path.Combine(directory, "sharing-credentials.json");
    }

    /// <inheritdoc />
    protected override string HostComputerName => Environment.MachineName;

    /// <inheritdoc />
    protected override bool IsProvisioned(Guid vmId, IReadOnlyList<SharedFolder> active)
    {
        lock (_lock)
        {
            return LoadCredentials().TryGetValue(vmId, out CredentialEntry? entry)
                ? entry.Provisioned.SequenceEqual(active)
                : active.Count == 0;
        }
    }

    /// <inheritdoc />
    protected override async Task ProvisionAsync(Guid vmId, IReadOnlyList<SharedFolder> active, CancellationToken cancellationToken)
    {
        CredentialEntry? old;
        lock (_lock)
        {
            old = LoadCredentials().GetValueOrDefault(vmId);
        }

        string password = old is not null ? Unprotect(old.ProtectedPassword) : NewPassword();
        var request = new ShareProvisionRequest(
            vmId, password, active, old?.Provisioned.Select(f => f.HostPath).ToList() ?? new List<string>());

        await RunProvisionerAsync(request, cancellationToken).ConfigureAwait(false);

        lock (_lock)
        {
            Dictionary<Guid, CredentialEntry> all = LoadCredentials();
            if (active.Count == 0)
            {
                all.Remove(vmId);
            }
            else
            {
                all[vmId] = new CredentialEntry(Protect(password), active.ToList());
            }

            SaveCredentials(all);
        }
    }

    /// <inheritdoc />
    protected override string? GetPassword(Guid vmId)
    {
        lock (_lock)
        {
            return LoadCredentials().TryGetValue(vmId, out CredentialEntry? entry) ? Unprotect(entry.ProtectedPassword) : null;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// The addresses of the Hyper-V virtual adapters (vEthernet) come first, because guests on the
    /// Default Switch or an internal switch reach the host there. Then the other IPv4 addresses, then the computer name.
    /// </remarks>
    protected override IReadOnlyList<string> GetHostAddresses()
    {
        var virtualAdapters = new List<string>();
        var others = new List<string>();
        foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            List<string> target = adapter.Name.StartsWith("vEthernet", StringComparison.OrdinalIgnoreCase) ? virtualAdapters : others;
            foreach (UnicastIPAddressInformation address in adapter.GetIPProperties().UnicastAddresses)
            {
                if (address.Address.AddressFamily == AddressFamily.InterNetwork)
                {
                    target.Add(address.Address.ToString());
                }
            }
        }

        return virtualAdapters.Concat(others).Append(Environment.MachineName).Distinct().ToList();
    }

    /// <summary>
    /// Runs the elevated helper: in this process when it is elevated, else in a new elevated process.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Token to stop the wait.</param>
    /// <returns>A task that completes when the helper is done.</returns>
    /// <exception cref="HyperVServiceException">The helper failed, or the user did not agree to the administrator prompt.</exception>
    private async Task RunProvisionerAsync(ShareProvisionRequest request, CancellationToken cancellationToken)
    {
        if (ShareProvisioner.IsElevated)
        {
            try
            {
                await Task.Run(() => ShareProvisioner.Apply(request), cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new HyperVServiceException($"Cannot set up the shared folders: {ex.Message}", ex);
            }
        }

        string requestPath = request.WriteToFile(_directory);
        string errorPath = requestPath + ShareProvisionRequest.ErrorFileExtension;
        try
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            start.ArgumentList.Add(ShareProvisionRequest.CommandLineOption);
            start.ArgumentList.Add(requestPath);

            using Process process = Process.Start(start)
                ?? throw new HyperVServiceException("Cannot start the shared folders helper.");
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                string detail = File.Exists(errorPath) ? await File.ReadAllTextAsync(errorPath, cancellationToken).ConfigureAwait(false) : $"exit code {process.ExitCode}";
                throw new HyperVServiceException($"Cannot set up the shared folders: {detail}");
            }
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            throw new HyperVServiceException(
                "Shared folders need administrator rights on this computer, to make a share and an account for the virtual machine. The settings did not change.", ex);
        }
        finally
        {
            File.Delete(requestPath);
            File.Delete(errorPath);
        }
    }

    /// <summary>
    /// Makes a random password of 32 characters with uppercase and lowercase letters, digits and symbols,
    /// so it agrees with the Windows complexity rules.
    /// </summary>
    /// <returns>The password.</returns>
    private static string NewPassword()
    {
        const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ", Lower = "abcdefghijkmnopqrstuvwxyz", Digits = "23456789", Symbols = "!#%+-=?@_~";
        const string All = Upper + Lower + Digits + Symbols;
        char[] chars = new char[32];
        chars[0] = Upper[RandomNumberGenerator.GetInt32(Upper.Length)];
        chars[1] = Lower[RandomNumberGenerator.GetInt32(Lower.Length)];
        chars[2] = Digits[RandomNumberGenerator.GetInt32(Digits.Length)];
        chars[3] = Symbols[RandomNumberGenerator.GetInt32(Symbols.Length)];
        for (int i = 4; i < chars.Length; i++)
        {
            chars[i] = All[RandomNumberGenerator.GetInt32(All.Length)];
        }

        RandomNumberGenerator.Shuffle(chars.AsSpan());
        return new string(chars);
    }

    /// <summary>Encrypts a password for the current user with DPAPI.</summary>
    /// <param name="password">The password.</param>
    /// <returns>The encrypted password in Base64.</returns>
    private static string Protect(string password) =>
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(password), Entropy, DataProtectionScope.CurrentUser));

    /// <summary>Decrypts a password that <see cref="Protect"/> encrypted.</summary>
    /// <param name="protectedPassword">The encrypted password in Base64.</param>
    /// <returns>The password.</returns>
    private static string Unprotect(string protectedPassword) =>
        Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(protectedPassword), Entropy, DataProtectionScope.CurrentUser));

    /// <summary>Reads the credentials file at the first call. Call this only while the lock is held.</summary>
    /// <returns>The entries.</returns>
    private Dictionary<Guid, CredentialEntry> LoadCredentials()
    {
        if (_credentials is not null)
        {
            return _credentials;
        }

        try
        {
            _credentials = JsonSerializer.Deserialize<Dictionary<Guid, CredentialEntry>>(File.ReadAllText(_credentialsPath)) ?? new();
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or JsonException)
        {
            _credentials = new();
        }

        return _credentials;
    }

    /// <summary>Writes the credentials file. Call this only while the lock is held.</summary>
    /// <param name="all">The entries.</param>
    private void SaveCredentials(Dictionary<Guid, CredentialEntry> all)
    {
        Directory.CreateDirectory(_directory);
        string temporary = _credentialsPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(all));
        File.Move(temporary, _credentialsPath, overwrite: true);
        _credentials = all;
    }

    /// <summary>
    /// The stored data of one virtual machine.
    /// </summary>
    /// <param name="ProtectedPassword">The account password, encrypted with DPAPI.</param>
    /// <param name="Provisioned">The folders that the host objects match.</param>
    private sealed record CredentialEntry(string ProtectedPassword, List<SharedFolder> Provisioned);
}
