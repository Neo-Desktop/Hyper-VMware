using System.Globalization;
using System.Text;

namespace HyperVmware.Displays;

/// <summary>
/// Where the sound of an enhanced session plays. The values are the same as the Remote Desktop
/// property AudioRedirectionMode and the .rdp file setting "audiomode".
/// </summary>
public enum AudioPlayback
{
    /// <summary>The sound plays on this computer.</summary>
    ThisComputer = 0,

    /// <summary>The sound plays in the virtual machine.</summary>
    RemoteComputer = 1,

    /// <summary>The sound does not play.</summary>
    DoNotPlay = 2,
}

/// <summary>
/// Where Windows key combinations (for example Alt+Tab) go. The values are the same as the Remote Desktop
/// property KeyboardHookMode and the .rdp file setting "keyboardhook".
/// </summary>
public enum WindowsKeyTarget
{
    /// <summary>The key combinations go to this computer.</summary>
    ThisComputer = 0,

    /// <summary>The key combinations go to the virtual machine.</summary>
    VirtualMachine = 1,

    /// <summary>The key combinations go to the virtual machine only in full screen.</summary>
    FullScreenOnly = 2,
}

/// <summary>
/// The local resources that an enhanced session gives to the guest, as on the "Local Resources" tab
/// of Hyper-V Virtual Machine Connection. A basic session ignores all values except <see cref="WindowsKeys"/>.
/// </summary>
/// <param name="Clipboard">True to share the clipboard.</param>
/// <param name="Printers">True to give the printers of this computer to the guest.</param>
/// <param name="SmartCards">True to give the smart cards of this computer to the guest.</param>
/// <param name="Drives">True to give all the drives of this computer to the guest.</param>
/// <param name="Audio">Where the sound of the guest plays.</param>
/// <param name="AudioRecording">True to give the microphone of this computer to the guest.</param>
/// <param name="WindowsKeys">Where Windows key combinations go.</param>
public sealed record ConsoleResources(
    bool Clipboard = true,
    bool Printers = true,
    bool SmartCards = true,
    bool Drives = false,
    AudioPlayback Audio = AudioPlayback.ThisComputer,
    bool AudioRecording = false,
    WindowsKeyTarget WindowsKeys = WindowsKeyTarget.FullScreenOnly)
{
    /// <summary>The default resources. They are the same as the defaults of Virtual Machine Connection.</summary>
    public static ConsoleResources Default { get; } = new();

    /// <summary>
    /// Adds the resource settings to the text of a Remote Desktop (.rdp) file, one setting on each line.
    /// </summary>
    /// <param name="text">The file text.</param>
    public void AppendRdpSettings(StringBuilder text)
    {
        ArgumentNullException.ThrowIfNull(text);
        AppendFlag(text, "redirectclipboard", Clipboard);
        AppendFlag(text, "redirectprinters", Printers);
        AppendFlag(text, "redirectsmartcards", SmartCards);
        text.AppendLine(Drives ? "drivestoredirect:s:*" : "drivestoredirect:s:");
        text.AppendLine(CultureInfo.InvariantCulture, $"audiomode:i:{(int)Audio}");
        AppendFlag(text, "audiocapturemode", AudioRecording);
        text.AppendLine(CultureInfo.InvariantCulture, $"keyboardhook:i:{(int)WindowsKeys}");
    }

    /// <summary>
    /// Adds one on/off setting to the text of a Remote Desktop file.
    /// </summary>
    /// <param name="text">The file text.</param>
    /// <param name="name">The setting name.</param>
    /// <param name="value">The value.</param>
    private static void AppendFlag(StringBuilder text, string name, bool value)
        => text.Append(name).Append(":i:").Append(value ? '1' : '0').AppendLine();
}
