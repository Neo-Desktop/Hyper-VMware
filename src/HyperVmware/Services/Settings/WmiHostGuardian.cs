using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Models.Settings;
using static HyperVmware.Services.Settings.WmiObjects;

namespace HyperVmware.Services.Settings;

/// <summary>
/// Uses the Host Guardian Service (HGS) client of a Hyper-V host, through the WMI namespace root\Microsoft\Windows\Hgs.
/// The HgsClient PowerShell module uses the same classes. The class reads the guarded state of the host,
/// tells the type of a key protector and makes local key protectors.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WmiHostGuardian
{
    private const string HgsNamespace = @"root\Microsoft\Windows\Hgs";
    private const string GuardianClass = "MSFT_HgsGuardian";
    private const string KeyProtectorClass = "MSFT_HgsKeyProtector";
    private const string ClientConfigurationClass = "MSFT_HgsClientConfiguration";
    private const string OutputName = "cmdletOutput";

    /// <summary>
    /// Makes a connected scope for the HGS namespace on the same host and with the same credentials as the Hyper-V scope.
    /// </summary>
    /// <param name="hyperVScope">The connected root\virtualization\v2 scope.</param>
    /// <returns>The connected HGS scope.</returns>
    /// <exception cref="ManagementException">The host has no HGS client.</exception>
    public static ManagementScope Connect(ManagementScope hyperVScope)
    {
        var path = new ManagementPath { Server = hyperVScope.Path.Server, NamespacePath = HgsNamespace };
        var scope = new ManagementScope(path, hyperVScope.Options);
        scope.Connect();
        return scope;
    }

    /// <summary>
    /// Reads the HGS client configuration of the host. Errors give <see cref="HostGuardianInfo.Unavailable"/>.
    /// </summary>
    /// <param name="hyperVScope">The connected root\virtualization\v2 scope.</param>
    /// <returns>The HGS client state.</returns>
    public static HostGuardianInfo ReadHost(ManagementScope hyperVScope)
    {
        try
        {
            ManagementScope scope = Connect(hyperVScope);
            using ManagementBaseObject? configuration = InvokeStatic(scope, ClientConfigurationClass, "Get", _ => { }, "Read the HGS client configuration");
            if (configuration is null)
            {
                return HostGuardianInfo.LocalMode;
            }

            return new HostGuardianInfo(true, ReadBool(configuration, "IsHostGuarded"), ReadString(configuration, "AttestationServerUrl"));
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or HyperVServiceException or UnauthorizedAccessException)
        {
            return HostGuardianInfo.Unavailable;
        }
    }

    /// <summary>
    /// Tells the type and the owner of a key protector. Errors give <see cref="KeyProtectorKind.Unknown"/>.
    /// </summary>
    /// <param name="hyperVScope">The connected root\virtualization\v2 scope.</param>
    /// <param name="bytes">The raw key protector from Msvm_SecurityService.GetKeyProtector.</param>
    /// <returns>The key protector information.</returns>
    public static KeyProtectorInfo Describe(ManagementScope hyperVScope, byte[]? bytes)
    {
        if (KeyProtectorBytes.IsEmpty(bytes))
        {
            return KeyProtectorInfo.None;
        }

        try
        {
            ManagementScope scope = Connect(hyperVScope);
            using ManagementBaseObject? protector = InvokeStatic(scope, KeyProtectorClass, "ConvertToByRawBytes", p => p["Bytes"] = bytes, "Read the key protector");
            if (protector is null)
            {
                return new KeyProtectorInfo(KeyProtectorKind.Unknown, string.Empty, 0);
            }

            string owner = Read(protector, "Owner") is ManagementBaseObject o ? ReadString(o, "Name") : string.Empty;
            int guardians = Read(protector, "Guardians") is ManagementBaseObject[] list ? list.Length : 0;
            return new KeyProtectorInfo(guardians > 0 ? KeyProtectorKind.Guarded : KeyProtectorKind.Local, owner, guardians);
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or HyperVServiceException or UnauthorizedAccessException)
        {
            return new KeyProtectorInfo(KeyProtectorKind.Unknown, string.Empty, 0);
        }
    }

    /// <summary>
    /// Makes a new local key protector, as Set-VMKeyProtector -NewLocalKeyProtector does. The owner is the guardian
    /// "UntrustedGuardian" of the host. When that guardian does not exist, the method makes it with self-signed certificates.
    /// </summary>
    /// <param name="hyperVScope">The connected root\virtualization\v2 scope.</param>
    /// <returns>The raw key protector bytes, for Msvm_SecurityService.SetKeyProtector.</returns>
    /// <exception cref="HyperVServiceException">The host has no HGS client, or a step failed.</exception>
    public static byte[] CreateLocalKeyProtector(ManagementScope hyperVScope)
    {
        ManagementScope scope;
        try
        {
            scope = Connect(hyperVScope);
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException)
        {
            throw new HyperVServiceException("Cannot make a key protector: the Host Guardian Service client is not available on the host. " + ex.Message, ex);
        }

        using ManagementBaseObject owner = GetOrCreateLocalGuardian(scope);
        using ManagementBaseObject protector = InvokeStatic(
            scope,
            KeyProtectorClass,
            "NewByGuardians",
            p =>
            {
                p["Owner"] = owner;
                p["AllowUntrustedRoot"] = true;
                p["AllowExpired"] = false;
            },
            "Make the key protector")
            ?? throw new HyperVServiceException("Make the key protector failed: the host gave no key protector.");

        return Read(protector, "RawData") as byte[] is { Length: > 0 } raw
            ? raw
            : throw new HyperVServiceException("Make the key protector failed: the key protector has no data.");
    }

    /// <summary>
    /// Gets the local guardian from the guardian store of the host, or makes it.
    /// </summary>
    /// <param name="scope">The connected HGS scope.</param>
    /// <returns>The guardian. The caller must release it.</returns>
    /// <exception cref="HyperVServiceException">The guardian cannot be made.</exception>
    private static ManagementBaseObject GetOrCreateLocalGuardian(ManagementScope scope)
    {
        ManagementObject? existing = First(scope, $"SELECT * FROM {GuardianClass} WHERE Name = '{KeyProtectorInfo.LocalGuardianName}'");
        if (existing is not null)
        {
            return existing;
        }

        return InvokeStatic(
            scope,
            GuardianClass,
            "NewByGenerateCertificates",
            p =>
            {
                p["Name"] = KeyProtectorInfo.LocalGuardianName;
                p["GenerateCertificates"] = true;
            },
            "Make the local guardian")
            ?? throw new HyperVServiceException("Make the local guardian failed: the host gave no guardian.");
    }

    /// <summary>
    /// Calls a static method of an HGS class and gives its "cmdletOutput" object.
    /// </summary>
    /// <param name="scope">The connected HGS scope.</param>
    /// <param name="className">The class name, for example MSFT_HgsGuardian.</param>
    /// <param name="method">The method name.</param>
    /// <param name="fill">Sets the input parameters.</param>
    /// <param name="step">A short description of the step, for the error message.</param>
    /// <returns>The output object, or null when the method gave none. The caller must release it.</returns>
    /// <exception cref="HyperVServiceException">The method failed.</exception>
    private static ManagementBaseObject? InvokeStatic(
        ManagementScope scope, string className, string method, Action<ManagementBaseObject> fill, string step)
    {
        using var target = new ManagementClass(scope, new ManagementPath(className), null);
        using ManagementBaseObject output = Invoke(scope, target, method, fill, step, CancellationToken.None);
        return output[OutputName] as ManagementBaseObject;
    }
}
