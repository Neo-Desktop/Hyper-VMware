using HyperVmware.EasyInstall.BootCommands;
using HyperVmware.EasyInstall.Iso;

namespace HyperVmware.EasyInstall.Answers;

/// <summary>
/// The answer disc of an Easy Install: its label, its files and the keys to type at the installer boot menu.
/// </summary>
/// <param name="VolumeLabel">The disc label that the installer looks for, for example "CIDATA".</param>
/// <param name="Files">The answer files.</param>
/// <param name="BootCommand">The keys to type after the virtual machine starts. Empty when no keys are necessary.</param>
public sealed record AnswerMedia(string VolumeLabel, IReadOnlyList<IsoFile> Files, BootCommand BootCommand)
{
    /// <summary>
    /// Makes the disc image.
    /// </summary>
    /// <param name="timestamp">The time to record on the disc. Null for the current time.</param>
    /// <returns>The ISO image data.</returns>
    public byte[] BuildImage(DateTimeOffset? timestamp = null) => IsoImageWriter.Build(VolumeLabel, Files, timestamp);
}
