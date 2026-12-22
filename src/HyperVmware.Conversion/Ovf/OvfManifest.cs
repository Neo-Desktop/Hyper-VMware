using System.Buffers;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using HyperVmware.Conversion.Model;

namespace HyperVmware.Conversion.Ovf;

/// <summary>
/// One line of an OVF manifest: the hash of one file of the package.
/// </summary>
/// <param name="Algorithm">The hash algorithm: SHA1, SHA256 or SHA512.</param>
/// <param name="FileName">The file name in the package.</param>
/// <param name="Hash">The expected hash as lowercase hexadecimal digits.</param>
public sealed record ManifestEntry(HashAlgorithmName Algorithm, string FileName, string Hash);

/// <summary>
/// The manifest (.mf) of an OVF package, and the check of the package files against it.
/// Each line is "SHA256(file.vmdk)= &lt;hexadecimal hash&gt;". VMware tools write SHA1 or SHA256.
/// </summary>
public sealed partial class OvfManifest
{
    /// <summary>The size of one read during the hash calculation.</summary>
    private const int ChunkSize = 1024 * 1024;

    /// <summary>
    /// Makes a manifest.
    /// </summary>
    /// <param name="entries">The lines.</param>
    private OvfManifest(IReadOnlyList<ManifestEntry> entries)
    {
        Entries = entries;
    }

    /// <summary>The lines of the manifest.</summary>
    public IReadOnlyList<ManifestEntry> Entries { get; }

    /// <summary>
    /// Reads a manifest. The method ignores lines that are not hash lines.
    /// </summary>
    /// <param name="text">The manifest text.</param>
    /// <returns>The manifest.</returns>
    /// <exception cref="ConversionException">A line has an algorithm that is not supported.</exception>
    public static OvfManifest Parse(string text)
    {
        var entries = new List<ManifestEntry>();
        foreach (string line in text.Split('\n'))
        {
            Match match = Line().Match(line.Trim());
            if (!match.Success)
            {
                continue;
            }

            HashAlgorithmName algorithm = match.Groups[1].Value.ToUpperInvariant() switch
            {
                "SHA1" => HashAlgorithmName.SHA1,
                "SHA256" => HashAlgorithmName.SHA256,
                "SHA512" => HashAlgorithmName.SHA512,
                string other => throw new ConversionException($"The manifest uses the hash algorithm {other}, which is not supported."),
            };
            entries.Add(new ManifestEntry(algorithm, match.Groups[2].Value, match.Groups[3].Value.ToLowerInvariant()));
        }

        return new OvfManifest(entries);
    }

    /// <summary>
    /// Makes the text of a manifest.
    /// </summary>
    /// <param name="entries">The lines.</param>
    /// <returns>The text.</returns>
    public static string Format(IEnumerable<ManifestEntry> entries) =>
        string.Concat(entries.Select(e => $"{e.Algorithm.Name}({e.FileName})= {e.Hash}\n"));

    /// <summary>
    /// Calculates the hash of each file of the manifest and compares it with the manifest.
    /// </summary>
    /// <param name="package">The package.</param>
    /// <param name="progress">Gets the fraction complete, from 0 to 1. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the check.</param>
    /// <exception cref="ConversionException">A file is missing or its hash is not the same.</exception>
    public void Verify(OvfPackage package, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var streams = new List<(ManifestEntry Entry, Stream Stream)>();
        try
        {
            foreach (ManifestEntry entry in Entries)
            {
                if (!package.Contains(entry.FileName))
                {
                    throw new ConversionException($"The manifest has the file \"{entry.FileName}\", but the package does not.");
                }

                streams.Add((entry, package.OpenFile(entry.FileName)));
            }

            long total = streams.Sum(s => s.Stream.Length);
            long done = 0;
            byte[] buffer = ArrayPool<byte>.Shared.Rent(ChunkSize);
            try
            {
                foreach ((ManifestEntry entry, Stream stream) in streams)
                {
                    using var hash = IncrementalHash.CreateHash(entry.Algorithm);
                    int read;
                    while ((read = stream.Read(buffer, 0, ChunkSize)) > 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        hash.AppendData(buffer, 0, read);
                        done += read;
                        progress?.Report(total == 0 ? 1 : (double)done / total);
                    }

                    string actual = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
                    if (actual != entry.Hash)
                    {
                        throw new ConversionException($"The file \"{entry.FileName}\" is damaged: its {entry.Algorithm.Name} hash is not the same as in the manifest. Copy the package again.");
                    }
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
        finally
        {
            foreach ((_, Stream stream) in streams)
            {
                stream.Dispose();
            }
        }
    }

    /// <summary>Matches a manifest line, for example "SHA256(disk1.vmdk)= 0a1b...".</summary>
    [GeneratedRegex(@"^(SHA\d+)\((.+)\)\s*=\s*([0-9a-fA-F]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex Line();
}

/// <summary>
/// The manifest check of one package. The importer runs it before the disk conversion when the user selects it.
/// </summary>
/// <param name="Package">The package.</param>
/// <param name="Manifest">The manifest.</param>
public sealed record ManifestCheck(OvfPackage Package, OvfManifest Manifest)
{
    /// <summary>
    /// Runs the check. See <see cref="OvfManifest.Verify"/>.
    /// </summary>
    /// <param name="progress">Gets the fraction complete. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the check.</param>
    public void Verify(IProgress<double>? progress, CancellationToken cancellationToken) => Manifest.Verify(Package, progress, cancellationToken);
}
