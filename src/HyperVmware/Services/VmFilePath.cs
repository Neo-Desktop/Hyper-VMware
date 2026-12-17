using System.IO;

namespace HyperVmware.Services;

/// <summary>
/// Gives the paths of the files that the application keeps for each virtual machine.
/// The form is &lt;root&gt;\&lt;host&gt;\&lt;vm id&gt;&lt;extension&gt;.
/// </summary>
public static class VmFilePath
{
    /// <summary>
    /// Gives the file path for a virtual machine. Characters that are not permitted in a file name are replaced with "_".
    /// </summary>
    /// <param name="root">The folder for the files.</param>
    /// <param name="host">The host name. The path uses lowercase.</param>
    /// <param name="vmId">The virtual machine GUID. The path uses uppercase.</param>
    /// <param name="extension">The file name extension, with the dot.</param>
    /// <returns>The full file path.</returns>
    public static string For(string root, string host, string vmId, string extension)
        => Path.Combine(root, Sanitize(host.ToLowerInvariant()), Sanitize(vmId.ToUpperInvariant()) + extension);

    /// <summary>
    /// Replaces the characters that are not permitted in a file name with "_".
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The safe name.</returns>
    private static string Sanitize(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        return string.Create(name.Length, name, (span, source) =>
        {
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];
                span[i] = Array.IndexOf(invalid, c) >= 0 ? '_' : c;
            }
        });
    }
}
