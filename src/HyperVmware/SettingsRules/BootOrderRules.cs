namespace HyperVmware.SettingsRules;

/// <summary>
/// Rules for the boot order of a generation 2 virtual machine. Hyper-V gives a drive a new boot entry when the drive moves,
/// so the boot order that the user selected must change to the new entries.
/// </summary>
public static class BootOrderRules
{
    /// <summary>
    /// Makes the boot order to send to the host. The entries keep the order that the user selected. An entry that the host replaced
    /// becomes its new entries. An entry that the host does not have now goes away. An entry that is only on the host goes last.
    /// </summary>
    /// <param name="wanted">The entries in the order that the user selected.</param>
    /// <param name="replaced">The new entries for each entry that went away when its drive moved.</param>
    /// <param name="current">The entries that the host has now.</param>
    /// <returns>The entries that the host has now, each one time, in the correct order.</returns>
    public static string[] Rebuild(
        IEnumerable<string> wanted, IReadOnlyDictionary<string, IReadOnlyList<string>> replaced, IReadOnlyList<string> current)
    {
        var left = new HashSet<string>(current, StringComparer.OrdinalIgnoreCase);
        var result = new List<string>(current.Count);

        // Remove gives false for an entry that the host does not have or that is already in the result.
        foreach (string entry in wanted)
        {
            if (left.Remove(entry))
            {
                result.Add(entry);
            }
            else if (replaced.TryGetValue(entry, out IReadOnlyList<string>? entries))
            {
                result.AddRange(entries.Where(left.Remove));
            }
        }

        result.AddRange(current.Where(left.Remove));
        return result.ToArray();
    }
}
