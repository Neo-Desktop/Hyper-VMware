namespace HyperVmware.Services;

/// <summary>
/// Checks virtual machine identifiers before they go into WQL queries.
/// </summary>
internal static class VmIds
{
    /// <summary>
    /// Checks a virtual machine identifier. Only a GUID is accepted, so the value cannot change a query.
    /// </summary>
    /// <param name="vmId">The identifier.</param>
    /// <returns>The GUID in uppercase, the form that Hyper-V uses.</returns>
    /// <exception cref="HyperVServiceException">The identifier is not a GUID.</exception>
    public static string Normalize(string vmId) =>
        Guid.TryParse(vmId, out Guid guid)
            ? guid.ToString().ToUpperInvariant()
            : throw new HyperVServiceException($"\"{vmId}\" is not a virtual machine identifier.");
}
