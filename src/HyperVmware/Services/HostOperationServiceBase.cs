using HyperVmware.Models;

namespace HyperVmware.Services;

/// <summary>
/// The base class of the services that do long operations on the host, for example export, import and clone.
/// It has the common checks for paths on the host, and it changes unexpected errors to
/// <see cref="HyperVServiceException"/>.
/// </summary>
public abstract class HostOperationServiceBase
{
    /// <summary>
    /// Removes the trailing path separators. A drive root (for example "D:\") keeps its separator.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The path without trailing separators.</returns>
    public static string TrimSeparators(string path)
    {
        string trimmed = path.Trim().TrimEnd('\\', '/');
        return trimmed.Length == 2 && trimmed[1] == ':' ? trimmed + "\\" : trimmed;
    }

    /// <summary>
    /// Makes sure that a value is a full path, for example "D:\Exports".
    /// A path on the host must be full, because the host has a different current folder.
    /// </summary>
    /// <param name="path">The path to check.</param>
    /// <param name="what">The name of the field for the message.</param>
    /// <exception cref="HyperVServiceException">The path is empty or not full.</exception>
    protected static void RequireRootedPath(string? path, string what)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new HyperVServiceException($"Type the {what}.");
        }

        string p = path.Trim();
        bool driveRooted = p.Length >= 3 && char.IsAsciiLetter(p[0]) && p[1] == ':' && (p[2] == '\\' || p[2] == '/');
        bool uncRooted = p.StartsWith(@"\\", StringComparison.Ordinal) && p.Length > 2;
        if (!driveRooted && !uncRooted)
        {
            throw new HyperVServiceException($"The {what} must be a full path on the host, for example D:\\Hyper-V\\Exports.");
        }
    }

    /// <summary>
    /// Gives true when <paramref name="candidate"/> is the same folder as <paramref name="folder"/> or a folder in it.
    /// The compare ignores case, because Windows paths ignore case.
    /// </summary>
    /// <param name="candidate">The folder to test.</param>
    /// <param name="folder">The parent folder.</param>
    /// <returns>True when the candidate is the folder or inside it.</returns>
    protected static bool IsSameOrInside(string candidate, string folder)
    {
        string a = TrimSeparators(candidate).Replace('/', '\\');
        string b = TrimSeparators(folder).Replace('/', '\\');
        return a.Equals(b, StringComparison.OrdinalIgnoreCase)
            || a.StartsWith(b.EndsWith('\\') ? b : b + "\\", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Runs an operation. Keeps <see cref="HyperVServiceException"/> and <see cref="OperationCanceledException"/>,
    /// and changes all other errors to <see cref="HyperVServiceException"/>.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="operation">The operation to run.</param>
    /// <param name="verb">The name of the operation for the message, for example "export".</param>
    /// <returns>The result of the operation.</returns>
    protected static async Task<T> RunAsync<T>(Func<Task<T>> operation, string verb)
    {
        try
        {
            return await operation();
        }
        catch (Exception ex) when (ex is not HyperVServiceException and not OperationCanceledException)
        {
            throw new HyperVServiceException($"The {verb} failed: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Runs an operation between a first progress value (0 percent) and a last progress value (100 percent).
    /// Errors change as in <see cref="RunAsync{T}"/>.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="operation">The operation to run.</param>
    /// <param name="verb">The name of the operation, for example "clone". The progress texts use it.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <returns>The result of the operation.</returns>
    protected static async Task<T> RunWithProgressAsync<T>(Func<Task<T>> operation, string verb, IProgress<VmTransferProgress>? progress)
    {
        progress?.Report(new VmTransferProgress(0, $"Starting the {verb}"));
        T result = await RunAsync(operation, verb);
        progress?.Report(new VmTransferProgress(100, $"{char.ToUpperInvariant(verb[0])}{verb[1..]} complete"));
        return result;
    }

    /// <summary>
    /// Gives true when a text is a correct file name on Windows: not empty, without the characters
    /// that Windows does not accept, and without a trailing dot or space.
    /// </summary>
    /// <param name="name">The name to test.</param>
    /// <returns>True for a correct name.</returns>
    protected static bool IsValidFileName(string name) =>
        name.Length > 0
        && name.IndexOfAny(InvalidNameCharacters) < 0
        && !name.EndsWith('.')
        && !name.EndsWith(' ');

    /// <summary>The characters that a Windows file name cannot have. The list is the same on all platforms.</summary>
    private static readonly char[] InvalidNameCharacters =
        "<>:\"/\\|?*".ToCharArray().Concat(Enumerable.Range(0, 32).Select(i => (char)i)).ToArray();
}
