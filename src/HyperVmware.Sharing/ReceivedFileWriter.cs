using HyperVmware.Sharing.Protocol;

namespace HyperVmware.Sharing;

/// <summary>
/// Writes the files that a guest sends into a folder on the host. The guest gives relative paths,
/// so this class makes each path safe before it uses it.
/// </summary>
/// <remarks>
/// <para>A path cannot leave the folder: ".." is refused, and a full path is refused.</para>
/// <para>Characters that Windows does not accept change to '_'. Device names such as "CON" get a '_' before them.</para>
/// <para>When the first part of a path is in use in the folder, the writer adds " (2)", " (3)" and so on.
/// The writer keeps the new name for the life of the object, so all files of one folder stay together.</para>
/// <para>The data goes to a ".part" file first. The final name appears only after all bytes came.</para>
/// </remarks>
public sealed class ReceivedFileWriter
{
    /// <summary>The most folder levels in a received path.</summary>
    public const int MaxDepth = 32;

    /// <summary>The longest name of one file or folder.</summary>
    private const int MaxComponentLength = 200;

    private static readonly System.Buffers.SearchValues<char> InvalidChars =
        System.Buffers.SearchValues.Create("<>:\"/\\|?*" + new string(Enumerable.Range(0, 32).Select(i => (char)i).ToArray()));

    private static readonly HashSet<string> DeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private readonly string _root;
    private readonly Dictionary<string, string> _topLevelNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Makes a writer for one folder. Use one writer for one connection of the guest.
    /// </summary>
    /// <param name="root">The folder for the received files. The writer makes it when necessary.</param>
    public ReceivedFileWriter(string root)
    {
        _root = Path.GetFullPath(root);
    }

    /// <summary>The folder for the received files.</summary>
    public string Root => _root;

    /// <summary>
    /// Changes a relative path from the guest to safe parts.
    /// </summary>
    /// <param name="relativePath">The path, with '/' or '\' between the parts.</param>
    /// <returns>The safe parts, one or more.</returns>
    /// <exception cref="InvalidDataException">The path is empty, full, too deep, or contains "..".</exception>
    public static IReadOnlyList<string> SanitizePath(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            throw new InvalidDataException("The file path is empty.");
        }

        if (relativePath[0] is '/' or '\\' || (relativePath.Length > 1 && relativePath[1] == ':'))
        {
            throw new InvalidDataException("The file path must be relative.");
        }

        var parts = new List<string>();
        foreach (string raw in relativePath.Split('/', '\\'))
        {
            if (raw.Length == 0 || raw == ".")
            {
                continue;
            }

            if (raw == "..")
            {
                throw new InvalidDataException("The file path must not contain \"..\".");
            }

            parts.Add(SanitizeComponent(raw));
        }

        if (parts.Count == 0)
        {
            throw new InvalidDataException("The file path has no file name.");
        }

        if (parts.Count > MaxDepth)
        {
            throw new InvalidDataException($"The file path has more than {MaxDepth} levels.");
        }

        return parts;
    }

    /// <summary>
    /// Gives the full host path for a relative guest path. The first part is made unique in the folder.
    /// </summary>
    /// <param name="relativePath">The path from the guest.</param>
    /// <returns>The full host path. It is always in <see cref="Root"/>.</returns>
    /// <exception cref="InvalidDataException">The path is not acceptable.</exception>
    public string ResolvePath(string? relativePath)
    {
        IReadOnlyList<string> parts = SanitizePath(relativePath);
        string top = parts[0];
        if (!_topLevelNames.TryGetValue(top, out string? resolved))
        {
            resolved = UniqueName(top, isFile: parts.Count == 1);
            _topLevelNames[top] = resolved;
        }

        string path = Path.Combine(_root, resolved);
        for (int i = 1; i < parts.Count; i++)
        {
            path = Path.Combine(path, parts[i]);
        }

        // A last check. The rules above already make this true.
        string full = Path.GetFullPath(path);
        if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new InvalidDataException("The file path is outside the folder.");
        }

        return full;
    }

    /// <summary>
    /// Receives one file from the protocol stream.
    /// </summary>
    /// <param name="source">The protocol stream. The next <paramref name="size"/> bytes are the file data.</param>
    /// <param name="fullPath">The target path from <see cref="ResolvePath"/>.</param>
    /// <param name="size">The file size.</param>
    /// <param name="cancellationToken">Token to stop the copy.</param>
    /// <returns>The final path. It is different from <paramref name="fullPath"/> when a file with that name came at the same time.</returns>
    /// <exception cref="IOException">The file cannot be written, or the stream ended early. The partial file is removed.</exception>
    public async Task<string> ReceiveAsync(FrameStream source, string fullPath, long size, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        string partial = fullPath + ".part";
        try
        {
            await using (var file = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None,
                FrameStream.BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                file.SetLength(size);
                await source.CopyBytesToAsync(file, size, cancellationToken).ConfigureAwait(false);
            }

            string final = File.Exists(fullPath) ? UniqueFilePath(fullPath) : fullPath;
            File.Move(partial, final);
            return final;
        }
        catch
        {
            TryDelete(partial);
            throw;
        }
    }

    /// <summary>
    /// Makes one file or folder name safe for Windows.
    /// </summary>
    /// <param name="name">The name. It is not empty.</param>
    /// <returns>The safe name.</returns>
    private static string SanitizeComponent(string name)
    {
        Span<char> chars = name.Length <= 256 ? stackalloc char[name.Length] : new char[name.Length];
        name.AsSpan().CopyTo(chars);
        int bad;
        while ((bad = chars.IndexOfAny(InvalidChars)) >= 0)
        {
            chars[bad] = '_';
        }

        string result = chars.ToString().TrimEnd(' ', '.');
        if (result.Length == 0)
        {
            result = "_";
        }

        if (result.Length > MaxComponentLength)
        {
            string extension = Path.GetExtension(result);
            if (extension.Length > 20)
            {
                extension = string.Empty;
            }

            result = result[..(MaxComponentLength - extension.Length)] + extension;
        }

        int dot = result.IndexOf('.');
        string stem = dot < 0 ? result : result[..dot];
        return DeviceNames.Contains(stem) ? "_" + result : result;
    }

    /// <summary>
    /// Gives a name that is not in use in the folder: the name, or the name with " (2)", " (3)" and so on.
    /// </summary>
    /// <param name="name">The wanted name.</param>
    /// <param name="isFile">True for a file. The number then goes before the extension.</param>
    /// <returns>The free name.</returns>
    private string UniqueName(string name, bool isFile)
    {
        if (!Exists(Path.Combine(_root, name)))
        {
            return name;
        }

        string stem = isFile ? Path.GetFileNameWithoutExtension(name) : name;
        string extension = isFile ? Path.GetExtension(name) : string.Empty;
        for (int i = 2; ; i++)
        {
            string candidate = $"{stem} ({i}){extension}";
            if (!Exists(Path.Combine(_root, candidate)))
            {
                return candidate;
            }
        }
    }

    /// <summary>
    /// Gives a free file path in the same folder as a path that is in use.
    /// </summary>
    /// <param name="path">The full path that is in use.</param>
    /// <returns>A free full path.</returns>
    private static string UniqueFilePath(string path)
    {
        string directory = Path.GetDirectoryName(path)!;
        string stem = Path.GetFileNameWithoutExtension(path);
        string extension = Path.GetExtension(path);
        for (int i = 2; ; i++)
        {
            string candidate = Path.Combine(directory, $"{stem} ({i}){extension}");
            if (!Exists(candidate))
            {
                return candidate;
            }
        }
    }

    /// <summary>Gives true when a file or a folder has the path.</summary>
    /// <param name="path">The full path.</param>
    /// <returns>True when the path is in use.</returns>
    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path) || File.Exists(path + ".part");

    /// <summary>Deletes a file and ignores errors.</summary>
    /// <param name="path">The file path.</param>
    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The partial file stays. It has the ".part" extension, so the user can see that it is not complete.
        }
    }
}
