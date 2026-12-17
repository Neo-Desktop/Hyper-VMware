using System.IO;
using System.Text.Json;
using HyperVmware.Sharing;

namespace HyperVmware.Services;

/// <summary>
/// The work for the elevated helper: make the host objects of one virtual machine match a folder list.
/// </summary>
/// <remarks>
/// The application writes the request to a file in the profile of the user, then starts itself as
/// administrator with "--provision-sharing FILE". The helper reads and deletes the file at once, because it contains a password.
/// </remarks>
/// <param name="VmId">The virtual machine GUID.</param>
/// <param name="Password">The password of the account of the virtual machine.</param>
/// <param name="Folders">The active folders. An empty list removes all objects of the virtual machine.</param>
/// <param name="PreviousHostPaths">The folders that had permissions for the account before. The helper removes those permissions.</param>
public sealed record ShareProvisionRequest(
    Guid VmId,
    string Password,
    IReadOnlyList<SharedFolder> Folders,
    IReadOnlyList<string> PreviousHostPaths)
{
    /// <summary>The command line option of the elevated helper.</summary>
    public const string CommandLineOption = "--provision-sharing";

    /// <summary>The extension of the file where the helper writes an error message.</summary>
    public const string ErrorFileExtension = ".error.txt";

    /// <summary>
    /// Writes the request to a new file that only the current user can read.
    /// </summary>
    /// <param name="directory">The folder for the file.</param>
    /// <returns>The file path.</returns>
    public string WriteToFile(string directory)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"provision-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(this));
        return path;
    }

    /// <summary>
    /// Reads a request file and deletes it.
    /// </summary>
    /// <param name="path">The file path.</param>
    /// <returns>The request.</returns>
    /// <exception cref="InvalidDataException">The file is not a request.</exception>
    public static ShareProvisionRequest ReadAndDelete(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<ShareProvisionRequest>(File.ReadAllText(path))
                ?? throw new InvalidDataException("The request file is empty.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("The request file is not valid.", ex);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
