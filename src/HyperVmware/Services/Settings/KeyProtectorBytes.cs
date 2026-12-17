namespace HyperVmware.Services.Settings;

/// <summary>
/// Rules for the raw key protector bytes that Msvm_SecurityService.GetKeyProtector gives.
/// </summary>
public static class KeyProtectorBytes
{
    /// <summary>
    /// The longest value that is a "null" key protector. A new virtual machine has the 4-byte value 00 00 00 04.
    /// A real key protector has thousands of bytes, because it holds the guardian certificates.
    /// </summary>
    public const int NullProtectorMaxLength = 16;

    /// <summary>
    /// Tells if the bytes are no key protector.
    /// </summary>
    /// <param name="bytes">The bytes from GetKeyProtector, or null.</param>
    /// <returns>True when the virtual machine has no real key protector.</returns>
    public static bool IsEmpty(byte[]? bytes) => bytes is null || bytes.Length <= NullProtectorMaxLength;
}
