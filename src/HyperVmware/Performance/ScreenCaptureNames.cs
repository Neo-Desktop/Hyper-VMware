using System.Globalization;

namespace HyperVmware.Performance;

/// <summary>
/// Makes the default file name of a screen capture.
/// </summary>
public static class ScreenCaptureNames
{
    /// <summary>The characters that a Windows file name cannot have. The list is the same on all platforms.</summary>
    private static readonly char[] Invalid =
        "<>:\"/\\|?*".ToCharArray().Concat(Enumerable.Range(0, 32).Select(i => (char)i)).ToArray();

    /// <summary>
    /// Gives a file name such as "Web 01 2026-12-18 14-05-09.png". Characters that Windows does not accept change to "_".
    /// </summary>
    /// <param name="vmName">The display name of the virtual machine.</param>
    /// <param name="time">The time of the capture.</param>
    /// <returns>The file name.</returns>
    public static string FileName(string vmName, DateTime time)
    {
        char[] chars = (vmName ?? string.Empty).Trim().ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (Array.IndexOf(Invalid, chars[i]) >= 0)
            {
                chars[i] = '_';
            }
        }

        string name = new string(chars).TrimEnd('.', ' ');
        if (name.Length == 0)
        {
            name = "Virtual machine";
        }

        return $"{name} {time.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture)}.png";
    }
}
