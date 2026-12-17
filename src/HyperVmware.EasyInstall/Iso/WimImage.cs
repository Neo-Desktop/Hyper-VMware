namespace HyperVmware.EasyInstall.Iso;

/// <summary>
/// One image in a Windows image file (install.wim or install.esd).
/// </summary>
/// <param name="Index">The image index, from 1. autounattend.xml selects the image with this index.</param>
/// <param name="Name">The image name, for example "Windows 11 Pro".</param>
/// <param name="DisplayName">The display name, for example "Windows Server 2022 Standard (Desktop Experience)". Can be empty.</param>
public sealed record WimImage(int Index, string Name, string DisplayName)
{
    /// <summary>The text to show to the user: the display name, or the name when there is no display name.</summary>
    public string DisplayLabel => string.IsNullOrWhiteSpace(DisplayName) ? Name : DisplayName;
}
