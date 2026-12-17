namespace HyperVmware.EasyInstall.GuestOs;

/// <summary>
/// One Windows edition that Easy Install can install, for example "Windows 11 Pro".
/// </summary>
/// <param name="Name">The display name of the edition.</param>
/// <param name="ImageIndex">
/// The index of the image in install.wim or install.esd. Null when the index is not known:
/// then Windows Setup selects the image from <paramref name="GenericKey"/>.
/// </param>
/// <param name="GenericKey">
/// The Microsoft generic installation key of the edition. This key selects the edition. It does not activate Windows.
/// Null when the edition does not use a key to select the image.
/// </param>
public sealed record WindowsEdition(string Name, int? ImageIndex, string? GenericKey)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}
