namespace HyperVmware.Services.Updates;

/// <summary>
/// The web addresses of the project on GitHub. The Help menu and the update check use them.
/// </summary>
public static class ProjectLinks
{
    /// <summary>The owner of the GitHub repository.</summary>
    public const string Owner = "neo-desktop";

    /// <summary>The name of the GitHub repository.</summary>
    public const string Repository = "hyper-vmware";

    /// <summary>The home page of the repository.</summary>
    public const string Home = "https://github.com/" + Owner + "/" + Repository;

    /// <summary>The Releases page, with the tagged releases and the nightly build.</summary>
    public const string Releases = Home + "/releases";

    /// <summary>The page of the rolling nightly prerelease.</summary>
    public const string NightlyRelease = Releases + "/tag/nightly";

    /// <summary>The folder with the documentation.</summary>
    public const string Documentation = Home + "/tree/main/docs";

    /// <summary>The license text (GNU AGPL version 3 only).</summary>
    public const string License = Home + "/blob/main/LICENSE";

    /// <summary>The licensing terms: the AGPL-3.0-only license, the commercial license and the contribution terms.</summary>
    public const string Licensing = Home + "/blob/main/LICENSING.md";

    /// <summary>The REST API address of the release list. The update check reads the newest 30 releases.</summary>
    public const string ReleasesApi = "https://api.github.com/repos/" + Owner + "/" + Repository + "/releases?per_page=30";

    /// <summary>
    /// Gives the address of one documentation file.
    /// </summary>
    /// <param name="fileName">The file name in the docs folder, for example "USER-GUIDE.md".</param>
    /// <returns>The address.</returns>
    public static string Doc(string fileName) => $"{Home}/blob/main/docs/{fileName}";

    /// <summary>
    /// Gives the address of a new issue with a title and a body. GitHub shows the form, and the user must send it.
    /// </summary>
    /// <param name="title">The title of the issue.</param>
    /// <param name="body">The body of the issue, in Markdown.</param>
    /// <returns>The address.</returns>
    public static string NewIssue(string title, string body) =>
        $"{Home}/issues/new?title={Uri.EscapeDataString(title)}&body={Uri.EscapeDataString(body)}";
}
