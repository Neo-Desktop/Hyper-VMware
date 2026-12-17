using System.Text.Json.Serialization;

namespace HyperVmware.Displays;

/// <summary>
/// A guest program that Unity mode starts as a RemoteApp program. Its windows show on the host desktop
/// as separate windows, without the guest desktop.
/// </summary>
/// <param name="DisplayName">The name in the menu.</param>
/// <param name="ExecutablePath">The path of the program in the guest. It can contain environment variables, for example "%SystemRoot%".</param>
/// <param name="Arguments">The command-line arguments. Empty for none.</param>
/// <param name="WorkingDirectory">The working directory in the guest. Empty for the default.</param>
public sealed record SeamlessProgram(string DisplayName, string ExecutablePath, string Arguments = "", string WorkingDirectory = "")
{
    /// <summary>
    /// The guest shell. In a RemoteApp session, Explorer starts as the shell when no shell runs.
    /// Then the guest taskbar and Start menu show on the host desktop, and each program that the user starts
    /// from them opens in its own window.
    /// </summary>
    public static SeamlessProgram Shell { get; } = new("Guest taskbar and Start menu", @"%SystemRoot%\explorer.exe");

    /// <summary>The programs that the Unity menu always shows.</summary>
    public static IReadOnlyList<SeamlessProgram> BuiltIn { get; } =
    [
        Shell,
        new("Command Prompt", @"%SystemRoot%\System32\cmd.exe"),
        new("Windows PowerShell", @"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"),
        new("Notepad", @"%SystemRoot%\System32\notepad.exe"),
    ];

    /// <summary>True when the guest must expand environment variables in the path or the working directory.</summary>
    [JsonIgnore]
    public bool ExpandPath => ExecutablePath.Contains('%') || WorkingDirectory.Contains('%');

    /// <summary>True when the guest must expand environment variables in the arguments.</summary>
    [JsonIgnore]
    public bool ExpandArguments => Arguments.Contains('%');

    /// <summary>
    /// Reads a command line, for example <c>"C:\Program Files\App\app.exe" -x</c> or <c>notepad.exe file.txt</c>.
    /// A path with spaces must be in double quotation marks.
    /// </summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="program">The program, or null when the command line is not correct.</param>
    /// <returns>True when the command line has a program path.</returns>
    public static bool TryParse(string? commandLine, out SeamlessProgram? program)
    {
        program = null;
        string text = commandLine?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return false;
        }

        string path;
        string arguments;
        if (text[0] == '"')
        {
            int close = text.IndexOf('"', 1);
            if (close < 0)
            {
                return false;
            }

            path = text[1..close].Trim();
            arguments = text[(close + 1)..].Trim();
        }
        else
        {
            int space = text.IndexOf(' ');
            path = space < 0 ? text : text[..space];
            arguments = space < 0 ? string.Empty : text[(space + 1)..].Trim();
        }

        if (path.Length == 0)
        {
            return false;
        }

        program = new SeamlessProgram(NameOf(path), path, arguments);
        return true;
    }

    /// <summary>
    /// Gives the command line of the program, with double quotation marks around a path that has spaces.
    /// </summary>
    /// <returns>The command line.</returns>
    public string ToCommandLine()
    {
        string path = ExecutablePath.Contains(' ') ? $"\"{ExecutablePath}\"" : ExecutablePath;
        return Arguments.Length == 0 ? path : $"{path} {Arguments}";
    }

    /// <summary>
    /// Gives a display name from a program path: the file name without the extension.
    /// </summary>
    /// <param name="path">The program path. The guest is Windows, so both '\' and '/' separate folders.</param>
    /// <returns>The name.</returns>
    private static string NameOf(string path)
    {
        int slash = path.LastIndexOfAny(['\\', '/']);
        string file = path[(slash + 1)..];
        int dot = file.LastIndexOf('.');
        return dot > 0 ? file[..dot] : file;
    }
}
