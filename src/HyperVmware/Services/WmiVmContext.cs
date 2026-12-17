using System.IO;
using System.Management;
using System.Runtime.Versioning;

namespace HyperVmware.Services;

/// <summary>
/// The shared WMI state and helpers of the services that change one virtual machine: the lazy
/// connection, the settings queries, the error conversion and the copy of files to the host.
/// </summary>
/// <remarks>
/// The services use this class as a member. They cannot use it as a base class, because they
/// already have a base class for their own shared logic.
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class WmiVmContext
{
    /// <summary>The VirtualSystemType of the running configuration of a virtual machine.</summary>
    public const string RealizedSystemType = "Microsoft:Hyper-V:System:Realized";

    private readonly object _scopeLock = new();
    private ManagementScope? _scope;

    /// <summary>
    /// Makes a context for one host. The context connects at the first use of <see cref="Scope"/>.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    public WmiVmContext(HostConnection connection)
    {
        Connection = connection;
    }

    /// <summary>The host and the credentials.</summary>
    public HostConnection Connection { get; }

    /// <summary>The host name for messages.</summary>
    public string HostDisplayName => Connection.IsLocal ? Environment.MachineName : Connection.Host;

    /// <summary>The connected WMI scope. The property connects at the first use.</summary>
    /// <exception cref="HyperVServiceException">The connection failed.</exception>
    public ManagementScope Scope
    {
        get
        {
            lock (_scopeLock)
            {
                return _scope ??= WmiHost.Connect(Connection, HostDisplayName);
            }
        }
    }

    /// <summary>
    /// Gets the realized settings of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID, in uppercase.</param>
    /// <returns>The Msvm_VirtualSystemSettingData instance.</returns>
    /// <exception cref="HyperVServiceException">The virtual machine does not exist.</exception>
    public ManagementObject GetSystemSettings(string vmId)
    {
        string wql = "SELECT * FROM Msvm_VirtualSystemSettingData WHERE VirtualSystemType = "
            + $"'{RealizedSystemType}' AND VirtualSystemIdentifier = '{vmId}'";
        foreach (ManagementObject settings in WmiHost.Query(Scope, wql))
        {
            return settings;
        }

        throw new HyperVServiceException($"The virtual machine {vmId} does not exist on {HostDisplayName}.");
    }

    /// <summary>
    /// Gets the first object of a WQL query on the virtual machine, or null.
    /// </summary>
    /// <param name="className">The WMI class.</param>
    /// <param name="vmId">The virtual machine GUID, in uppercase. The query uses SystemName = vmId.</param>
    /// <returns>The object, or null when there is none.</returns>
    public ManagementObject? GetBySystemName(string className, string vmId)
    {
        foreach (ManagementObject item in WmiHost.Query(Scope, $"SELECT * FROM {className} WHERE SystemName = '{vmId}'"))
        {
            return item;
        }

        return null;
    }

    /// <summary>
    /// Gets the resource settings of a virtual machine, of one class and optionally one subtype.
    /// </summary>
    /// <param name="settings">The settings of the virtual machine.</param>
    /// <param name="className">The resource class, for example Msvm_StorageAllocationSettingData.</param>
    /// <param name="subType">The ResourceSubType to keep, or null to keep all.</param>
    /// <returns>The resource settings.</returns>
    public static List<ManagementObject> GetResources(ManagementObject settings, string className, string? subType)
    {
        return settings.GetRelated(className)
            .Cast<ManagementObject>()
            .Where(r => subType is null || IsSubType(r, subType))
            .ToList();
    }

    /// <summary>
    /// Gives true when a resource has a ResourceSubType.
    /// </summary>
    /// <param name="resource">The resource settings.</param>
    /// <param name="subType">The subtype to compare.</param>
    /// <returns>True when the subtypes are equal.</returns>
    public static bool IsSubType(ManagementBaseObject resource, string subType) =>
        string.Equals(resource["ResourceSubType"] as string, subType, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gives the comparison key of the parent of a resource.
    /// </summary>
    /// <param name="resource">The resource settings.</param>
    /// <returns>The key, or an empty string when the resource has no parent.</returns>
    public static string ParentKey(ManagementBaseObject resource) =>
        resource["Parent"] is string parent && parent.Length > 0 ? WmiHost.PathKey(parent) : string.Empty;

    /// <summary>
    /// Runs a WMI operation and changes WMI errors to <see cref="HyperVServiceException"/>.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="action">A short text for error messages.</param>
    /// <param name="operation">The operation.</param>
    /// <returns>The result of the operation.</returns>
    /// <exception cref="HyperVServiceException">The operation failed.</exception>
    public T Run<T>(string action, Func<T> operation)
    {
        try
        {
            return operation();
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException)
        {
            throw new HyperVServiceException($"{action} failed on {HostDisplayName}: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Gives the UNC path of a local folder of the host, through its administrative share. For example,
    /// C:\ProgramData\X on HOST gives \\HOST\C$\ProgramData\X.
    /// </summary>
    /// <param name="hostPath">A full path on the host, with a drive letter.</param>
    /// <returns>The UNC path.</returns>
    public string ToAdminShare(string hostPath) =>
        $@"\\{Connection.Host}\{hostPath.Replace(":", "$", StringComparison.Ordinal)}";

    /// <summary>
    /// Copies a file to a remote host through the administrative share. The copy goes to a temporary name first.
    /// </summary>
    /// <param name="localPath">The file on this computer.</param>
    /// <param name="hostPath">The target path on the host.</param>
    /// <param name="overwrite">False skips the copy when the target exists.</param>
    /// <exception cref="IOException">The copy failed.</exception>
    /// <exception cref="UnauthorizedAccessException">The user has no access to the administrative share.</exception>
    public void CopyToHost(string localPath, string hostPath, bool overwrite)
    {
        string uncPath = ToAdminShare(hostPath);
        if (!overwrite && File.Exists(uncPath))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(uncPath)!);
        string temporary = uncPath + ".tmp";
        File.Copy(localPath, temporary, overwrite: true);
        File.Move(temporary, uncPath, overwrite: true);
    }
}
