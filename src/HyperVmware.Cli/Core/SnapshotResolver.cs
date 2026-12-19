using HyperVmware.Models.Snapshots;

namespace HyperVmware.Cli.Core;

/// <summary>
/// Finds the checkpoint (snapshot) that a command line names, as vmrun does: by name, or by a path of names
/// that starts at the first checkpoint, for example "Base/Updates". hvrun also accepts the checkpoint GUID.
/// </summary>
public static class SnapshotResolver
{
    /// <summary>The character between the names of a checkpoint path.</summary>
    public const char PathSeparator = '/';

    /// <summary>
    /// Finds a checkpoint in a tree.
    /// </summary>
    /// <param name="tree">The checkpoint tree of the virtual machine.</param>
    /// <param name="nameOrPath">The GUID, the name or the path of the checkpoint. The name comparison ignores case.</param>
    /// <returns>The node of the checkpoint.</returns>
    /// <exception cref="CliException">No checkpoint has the name, or more than one checkpoint has it.</exception>
    public static SnapshotTreeNode Find(SnapshotTree tree, string nameOrPath)
    {
        if (Guid.TryParse(nameOrPath, out Guid id) && tree.Find(id.ToString()) is { } byId)
        {
            return byId;
        }

        List<SnapshotTreeNode> matches = nameOrPath.Contains(PathSeparator)
            ? FindByPath(tree, nameOrPath)
            : tree.Nodes.Where(n => n.Kind == SnapshotNodeKind.Snapshot && NameIs(n, nameOrPath)).ToList();

        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new CliException($"The snapshot \"{nameOrPath}\" does not exist."),
            _ => throw new CliException(
                $"More than one snapshot has the name \"{nameOrPath}\". Use a path or the GUID: "
                + string.Join(", ", matches.Select(m => $"{PathOf(m)} ({m.Snapshot!.Id})")) + "."),
        };
    }

    /// <summary>
    /// Gives the path of a checkpoint: the names from the first checkpoint to this checkpoint, with "/" between them.
    /// </summary>
    /// <param name="node">The node of the checkpoint.</param>
    /// <returns>The path, for example "Base/Updates".</returns>
    public static string PathOf(SnapshotTreeNode node)
    {
        var names = new Stack<string>();
        for (SnapshotTreeNode? n = node; n?.Snapshot is not null; n = n.Parent)
        {
            names.Push(n.Snapshot.Name);
        }

        return string.Join(PathSeparator, names);
    }

    /// <summary>
    /// Follows a path of names from the root of the tree. Each name can match more than one child,
    /// so the search keeps all the nodes that match at each level.
    /// </summary>
    /// <param name="tree">The checkpoint tree.</param>
    /// <param name="path">The path, for example "Base/Updates".</param>
    /// <returns>The nodes at the end of the path.</returns>
    private static List<SnapshotTreeNode> FindByPath(SnapshotTree tree, string path)
    {
        List<SnapshotTreeNode> level = [tree.Root];
        foreach (string name in path.Split(PathSeparator))
        {
            level = level
                .SelectMany(n => n.Children)
                .Where(c => c.Kind == SnapshotNodeKind.Snapshot && NameIs(c, name))
                .ToList();
            if (level.Count == 0)
            {
                break;
            }
        }

        return level;
    }

    /// <summary>
    /// Tells if a checkpoint has a name. The comparison ignores case.
    /// </summary>
    /// <param name="node">The checkpoint node.</param>
    /// <param name="name">The name.</param>
    /// <returns>True when the names are the same.</returns>
    private static bool NameIs(SnapshotTreeNode node, string name) =>
        node.Snapshot!.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
}
