namespace HyperVmware.Services.HostFiles;

/// <summary>
/// Gives a small sample file system. Use it to run the file dialog without a remote host.
/// </summary>
public sealed class DemoHostFileBrowser : IHostFileBrowser
{
    private static readonly DateTime Changed = new(2026, 3, 14, 9, 30, 0);

    private static readonly HostFileItem[] Items =
    {
        new(@"C:\", true),
        new(@"D:\", true),
        new(@"C:\Windows", true, 0, Changed),
        new(@"C:\Virtual Machines", true, 0, Changed),
        new(@"D:\ISO", true, 0, Changed),
        new(@"D:\VMs", true, 0, Changed),
        new(@"D:\ISO\debian-13-netinst.iso", false, 783_286_272, Changed),
        new(@"D:\ISO\ubuntu-26.04-live-server-amd64.iso", false, 2_754_981_888, Changed),
        new(@"D:\ISO\windows-server-2025.iso", false, 6_014_152_704, Changed),
        new(@"D:\ISO\readme.txt", false, 1_204, Changed),
        new(@"D:\VMs\Web 01", true, 0, Changed),
        new(@"D:\VMs\Web 01\Web 01.vhdx", false, 24_696_061_952, Changed),
    };

    /// <inheritdoc />
    public Task<IReadOnlyList<HostFileItem>> ListAsync(string folder, CancellationToken cancellationToken = default)
    {
        string wanted = folder.Length == 0 ? string.Empty : HostPaths.Trim(folder);
        if (wanted.Length > 0 && !Items.Any(i => i.IsFolder && i.Path.Equals(wanted, StringComparison.OrdinalIgnoreCase)))
        {
            throw new HyperVServiceException($"The folder {folder} is not on the host.");
        }

        return Task.FromResult(HostFileItem.Sort(Items.Where(i => HostPaths.Parent(i.Path).Equals(wanted, StringComparison.OrdinalIgnoreCase))));
    }
}
