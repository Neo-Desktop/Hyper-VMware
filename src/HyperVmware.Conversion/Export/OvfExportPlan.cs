using HyperVmware.Conversion.Model;
using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.Conversion.Export;

/// <summary>
/// One export: the virtual machine, the target file and the choices of the user.
/// </summary>
/// <param name="Machine">The virtual machine.</param>
/// <param name="TargetPath">The full path of the .ova or .ovf file on the host. The extension selects the format.</param>
/// <param name="Guest">The guest operating system type for VMware.</param>
/// <param name="WriteManifest">True to write a manifest with the SHA-256 hash of each file.</param>
public sealed record OvfExportPlan(ExportMachine Machine, string TargetPath, VmwareGuestType Guest, bool WriteManifest = true)
{
    /// <summary>The extension of a package in one file.</summary>
    public const string OvaExtension = ".ova";

    /// <summary>The extension of a descriptor with its files in the same folder.</summary>
    public const string OvfExtension = ".ovf";

    /// <summary>True for one .ova file. False for an .ovf file and its disk files.</summary>
    public bool IsOva => TargetPath.EndsWith(OvaExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The name of the package files without an extension. It has only letters, digits, ".", "_" and "-", because
    /// OVF file references are URIs, and a tar header has only 100 bytes for a name.
    /// </summary>
    public string BaseName
    {
        get
        {
            string name = HostPath.GetFileNameWithoutExtension(TargetPath);
            string safe = new string(name.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '-').Take(60).ToArray()).Trim('-', '.');
            return safe.Length > 0 ? safe : "vm";
        }
    }

    /// <summary>The name of the descriptor. An .ovf file keeps the name that the user typed.</summary>
    public string DescriptorName => IsOva ? BaseName + OvfExtension : HostPath.GetFileName(TargetPath);

    /// <summary>The name of the manifest. The OVF standard needs the name of the descriptor with ".mf".</summary>
    public string ManifestName => HostPath.GetFileNameWithoutExtension(DescriptorName) + ".mf";

    /// <summary>The names of the disk files, in the order of the disks.</summary>
    public IReadOnlyList<string> DiskNames => Machine.Disks.Select((_, i) => FormattableString.Invariant($"{BaseName}-disk{i + 1}.vmdk")).ToArray();

    /// <summary>The full paths of the files on the host that the export makes.</summary>
    public IReadOnlyList<string> TargetFiles
    {
        get
        {
            if (IsOva)
            {
                return new[] { TargetPath };
            }

            string folder = HostPath.GetFolder(TargetPath);
            IEnumerable<string> names = DiskNames.Append(DescriptorName);
            return (WriteManifest ? names.Append(ManifestName) : names).Select(n => HostPath.Combine(folder, n)).ToArray();
        }
    }

    /// <summary>
    /// Makes sure that the target path is correct.
    /// </summary>
    /// <exception cref="ConversionException">The path is not a full path, or it is not an .ova or .ovf file.</exception>
    public void Validate()
    {
        if (!HostPath.IsFullPath(TargetPath))
        {
            throw new ConversionException("Type the full path of the file on the host, for example D:\\Exports\\Web01.ova.");
        }

        if (!IsOva && !TargetPath.EndsWith(OvfExtension, StringComparison.OrdinalIgnoreCase))
        {
            throw new ConversionException("The file name must end with .ova or .ovf.");
        }

        if (!HostPath.IsValidName(HostPath.GetFileName(TargetPath)) || HostPath.GetFileName(TargetPath).Length <= OvaExtension.Length)
        {
            throw new ConversionException("The file name is not a valid Windows file name.");
        }
    }
}
