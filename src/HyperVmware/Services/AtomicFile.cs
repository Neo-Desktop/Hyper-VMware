using System.IO;
using System.Text;

namespace HyperVmware.Services;

/// <summary>
/// Writes files so that a failure or a crash cannot leave half a file.
/// The methods write a temporary file first and then replace the old file.
/// </summary>
/// <remarks>
/// The saved host list, the library and the preferences use these methods. The methods do not catch exceptions:
/// the caller decides what to do when the disk refuses the write.
/// </remarks>
public static class AtomicFile
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// Writes a file with a callback. The method makes the folder when it is not there.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="write">Writes the content to the stream of the temporary file.</param>
    /// <exception cref="IOException">The disk refused the write.</exception>
    /// <exception cref="UnauthorizedAccessException">The user cannot write to the folder.</exception>
    public static void Write(string path, Action<Stream> write)
    {
        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string temp = full + ".tmp";
        using (FileStream stream = File.Create(temp))
        {
            write(stream);
        }

        File.Move(temp, full, overwrite: true);
    }

    /// <summary>
    /// Writes text to a file as UTF-8 without a byte order mark.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="text">The text.</param>
    /// <exception cref="IOException">The disk refused the write.</exception>
    /// <exception cref="UnauthorizedAccessException">The user cannot write to the folder.</exception>
    public static void WriteAllText(string path, string text) => Write(path, stream =>
    {
        byte[] bytes = Utf8NoBom.GetBytes(text);
        stream.Write(bytes, 0, bytes.Length);
    });
}
