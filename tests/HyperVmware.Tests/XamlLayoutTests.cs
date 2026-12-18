using System.IO;
using System.Xml.Linq;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the XAML layout of the application. These tests read the XAML files as XML and do not start WPF.
/// </summary>
public sealed class XamlLayoutTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    /// <summary>
    /// In a grid that has more than one row or column, two children must not use the same cell.
    /// A child that sets Visibility is not examined, because a toggled overlay can share a cell on purpose.
    /// </summary>
    [Fact]
    public void GridChildrenDoNotShareCells()
    {
        var collisions = new List<string>();
        foreach (var path in XamlFiles())
        {
            var document = XDocument.Load(path, LoadOptions.SetLineInfo);
            foreach (var grid in document.Descendants(Presentation + "Grid"))
            {
                collisions.AddRange(FindCollisions(grid, Path.GetFileName(path)));
            }
        }

        Assert.True(collisions.Count == 0, "Grid children share a cell:" + Environment.NewLine + string.Join(Environment.NewLine, collisions));
    }

    /// <summary>
    /// Finds the children of one grid that use the same row and column as an earlier child.
    /// </summary>
    /// <param name="grid">The grid element.</param>
    /// <param name="fileName">The file name for the message.</param>
    /// <returns>One message for each collision.</returns>
    private static IEnumerable<string> FindCollisions(XElement grid, string fileName)
    {
        var rows = grid.Element(Presentation + "Grid.RowDefinitions")?.Elements().Count() ?? 1;
        var columns = grid.Element(Presentation + "Grid.ColumnDefinitions")?.Elements().Count() ?? 1;
        if (rows <= 1 && columns <= 1)
        {
            yield break;
        }

        var used = new Dictionary<(int Row, int Column), int>();
        foreach (var child in grid.Elements())
        {
            if (child.Name.LocalName.StartsWith("Grid.", StringComparison.Ordinal) || child.Attribute("Visibility") is not null)
            {
                continue;
            }

            var cell = (Cell(child, "Grid.Row"), Cell(child, "Grid.Column"));
            var line = ((System.Xml.IXmlLineInfo)child).LineNumber;
            if (used.TryGetValue(cell, out var firstLine))
            {
                yield return $"{fileName}:{line} uses row {cell.Item1}, column {cell.Item2}, which line {firstLine} also uses.";
            }
            else
            {
                used.Add(cell, line);
            }
        }
    }

    /// <summary>
    /// Reads a Grid.Row or Grid.Column attribute. A missing attribute is cell 0.
    /// </summary>
    /// <param name="element">The child element.</param>
    /// <param name="name">The attribute name.</param>
    /// <returns>The cell index.</returns>
    private static int Cell(XElement element, string name) =>
        int.TryParse(element.Attribute(name)?.Value, out var value) ? value : 0;

    /// <summary>
    /// Finds the XAML files of the application in the source tree.
    /// </summary>
    /// <returns>The paths of the XAML files.</returns>
    private static IEnumerable<string> XamlFiles()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "HyperVmware.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        var files = Directory.EnumerateFiles(Path.Combine(directory.FullName, "src"), "*.xaml", SearchOption.AllDirectories)
            .Where(path => !path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .ToList();
        Assert.NotEmpty(files);
        return files;
    }
}
