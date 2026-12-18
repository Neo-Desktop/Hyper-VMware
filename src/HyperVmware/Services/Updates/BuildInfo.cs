using System.Runtime.InteropServices;
using System.Text;

namespace HyperVmware.Services.Updates;

/// <summary>
/// The build and system data for the About box and for a problem report.
/// </summary>
/// <param name="Version">The running version.</param>
/// <param name="Runtime">The .NET runtime, for example ".NET 8.0.11".</param>
/// <param name="OperatingSystem">The operating system, for example "Microsoft Windows 10.0.26100".</param>
/// <param name="Architecture">The processor architecture of the process, for example "X64".</param>
public sealed record BuildInfo(AppVersion Version, string Runtime, string OperatingSystem, string Architecture)
{
    /// <summary>
    /// Reads the data of the running process.
    /// </summary>
    /// <param name="version">The running version.</param>
    /// <returns>The data.</returns>
    public static BuildInfo ForCurrentProcess(AppVersion version) => new(
        version,
        RuntimeInformation.FrameworkDescription,
        RuntimeInformation.OSDescription,
        RuntimeInformation.ProcessArchitecture.ToString());

    /// <summary>The kind of build: "Nightly build", "Prerelease" or "Release".</summary>
    public string Channel => Version.IsNightly ? "Nightly build" : Version.IsPrerelease ? "Prerelease" : "Release";

    /// <summary>The first 12 characters of the commit, or "unknown".</summary>
    public string Commit => Version.Build.Length == 0 ? "unknown" : Version.Build[..Math.Min(12, Version.Build.Length)];

    /// <summary>
    /// Gives the data as label and value pairs, in the order of the About box.
    /// </summary>
    /// <returns>The pairs.</returns>
    public IReadOnlyList<(string Label, string Value)> ToPairs() => new[]
    {
        ("Version", Version.ToString()),
        ("Build", Channel),
        ("Commit", Commit),
        ("Runtime", Runtime),
        ("Operating system", OperatingSystem),
        ("Architecture", Architecture),
    };

    /// <summary>
    /// Gives the data as Markdown lines, for the clipboard and for a problem report.
    /// </summary>
    /// <returns>One "- Label: value" line for each pair.</returns>
    public string ToMarkdown()
    {
        var text = new StringBuilder();
        foreach ((string label, string value) in ToPairs())
        {
            text.Append("- ").Append(label).Append(": ").Append(value).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>
    /// Gives the body of a new problem report, with headings for the user and the build data.
    /// </summary>
    /// <returns>The Markdown text.</returns>
    public string ToIssueBody() =>
        "## What happened\n\n\n## What you expected\n\n\n## Steps to reproduce\n\n1. \n\n## Environment\n\n" + ToMarkdown();
}
