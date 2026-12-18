using System.IO;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Finds files of the source tree for tests that read the source as text or XML.
/// </summary>
internal static class SourceTree
{
    /// <summary>
    /// Finds the root folder of the repository: the folder that has HyperVmware.sln.
    /// </summary>
    /// <returns>The full path of the root folder.</returns>
    public static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "HyperVmware.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }

    /// <summary>
    /// Finds the XAML files of the application in the source tree.
    /// </summary>
    /// <returns>The paths of the XAML files.</returns>
    public static IReadOnlyList<string> XamlFiles()
    {
        var files = Directory.EnumerateFiles(Path.Combine(Root(), "src"), "*.xaml", SearchOption.AllDirectories)
            .Where(path => !path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .ToList();
        Assert.NotEmpty(files);
        return files;
    }

    /// <summary>
    /// Gives the full path of a file of the application project.
    /// </summary>
    /// <param name="relativePath">The path under src/HyperVmware, with forward slashes.</param>
    /// <returns>The full path.</returns>
    public static string AppFile(string relativePath) =>
        Path.Combine([Root(), "src", "HyperVmware", .. relativePath.Split('/')]);
}
