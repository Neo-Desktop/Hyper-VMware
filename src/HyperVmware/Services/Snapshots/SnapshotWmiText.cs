namespace HyperVmware.Services.Snapshots;

/// <summary>
/// Text helpers for the checkpoint data in WMI. This class does not use WMI, so the unit tests can run on all computers.
/// </summary>
public static class SnapshotWmiText
{
    private const string InstancePrefix = "Microsoft:";
    private const string InstanceKey = "InstanceID=\"";

    /// <summary>
    /// Makes the InstanceID of the Msvm_VirtualSystemSettingData of a checkpoint.
    /// </summary>
    /// <param name="snapshotId">The checkpoint GUID.</param>
    /// <returns>The InstanceID, for example "Microsoft:5D3B0E5E-...".</returns>
    public static string ToInstanceId(Guid snapshotId) => InstancePrefix + snapshotId.ToString().ToUpperInvariant();

    /// <summary>
    /// Makes the InstanceID of a checkpoint from its GUID text. The clone and export services use the InstanceID.
    /// </summary>
    /// <param name="snapshotId">The checkpoint GUID as text.</param>
    /// <returns>The InstanceID, or the text without a change when it is not a GUID (for example a sample ID).</returns>
    public static string ToInstanceId(string snapshotId) =>
        Guid.TryParse(snapshotId, out Guid guid) ? ToInstanceId(guid) : snapshotId;

    /// <summary>
    /// Gets the GUID from an InstanceID of the form "Microsoft:&lt;GUID&gt;".
    /// </summary>
    /// <param name="instanceId">The InstanceID value.</param>
    /// <returns>The GUID in upper case, or null when the value has a different form.</returns>
    public static string? FromInstanceId(string? instanceId)
    {
        if (instanceId is null || !instanceId.StartsWith(InstancePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return Guid.TryParse(instanceId.AsSpan(InstancePrefix.Length), out Guid guid)
            ? guid.ToString().ToUpperInvariant()
            : null;
    }

    /// <summary>
    /// Gets the checkpoint GUID from the WMI object path in the Parent property of a
    /// Msvm_VirtualSystemSettingData, for example
    /// <c>\\HOST\root\virtualization\v2:Msvm_VirtualSystemSettingData.InstanceID="Microsoft:5D3B..."</c>.
    /// </summary>
    /// <param name="path">The object path. Can be null or empty.</param>
    /// <returns>The GUID in upper case, or null when the path has no checkpoint InstanceID.</returns>
    public static string? FromObjectPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        int start = path.IndexOf(InstanceKey, StringComparison.OrdinalIgnoreCase);
        if (start < 0)
        {
            return null;
        }

        start += InstanceKey.Length;
        int end = path.IndexOf('"', start);
        return end < 0 ? null : FromInstanceId(path[start..end]);
    }
}
