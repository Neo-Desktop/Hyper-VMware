namespace HyperVmware.Library;

/// <summary>
/// The team settings of a library folder. A team is a group of virtual machines that power on and power off
/// together, as a team in VMware Workstation. The members are the virtual machines in the folder and in its subfolders.
/// </summary>
public sealed class LibraryTeam
{
    /// <summary>The default time between the start of two members, in seconds.</summary>
    public const int DefaultStartDelaySeconds = 10;

    /// <summary>The maximum time between the start of two members, in seconds (10 minutes).</summary>
    public const int MaxStartDelaySeconds = 600;

    /// <summary>
    /// The time between the start of two members, in seconds. During Power On, the team waits this time
    /// after each member starts, so that a server (for example a domain controller) is ready before its clients start.
    /// </summary>
    public int StartDelaySeconds { get; set; } = DefaultStartDelaySeconds;

    /// <summary>
    /// The virtual machine GUIDs in start order. Members that are not in the list start after the listed members, in name order.
    /// The list can have GUIDs of virtual machines that are not members now. The team ignores them.
    /// </summary>
    public List<string> StartOrder { get; set; } = new();

    /// <summary>The time between the start of two members.</summary>
    public TimeSpan StartDelay => TimeSpan.FromSeconds(StartDelaySeconds);

    /// <summary>
    /// Makes a copy of the settings. A change to the copy does not change this object.
    /// </summary>
    /// <returns>The copy.</returns>
    public LibraryTeam Clone() => new() { StartDelaySeconds = StartDelaySeconds, StartOrder = StartOrder.ToList() };

    /// <summary>
    /// Makes a clean copy of stored team settings: the delay is in the permitted range, and the start order
    /// has no empty or duplicate GUIDs (case is ignored).
    /// </summary>
    /// <param name="team">The stored settings. Null gives null.</param>
    /// <returns>The clean copy, or null when <paramref name="team"/> is null.</returns>
    public static LibraryTeam? Normalize(LibraryTeam? team)
    {
        if (team is null)
        {
            return null;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>((team.StartOrder ?? new List<string>()).Count);
        foreach (string? id in team.StartOrder ?? new List<string>())
        {
            if (!string.IsNullOrWhiteSpace(id) && seen.Add(id.Trim()))
            {
                order.Add(id.Trim());
            }
        }

        return new LibraryTeam
        {
            StartDelaySeconds = Math.Clamp(team.StartDelaySeconds, 0, MaxStartDelaySeconds),
            StartOrder = order,
        };
    }

    /// <summary>
    /// Gives true when two team settings are equal: the same delay and the same start order (case is ignored).
    /// </summary>
    /// <param name="a">The first settings, or null.</param>
    /// <param name="b">The second settings, or null.</param>
    /// <returns>True when both are null, or both have the same values.</returns>
    public static bool AreEqual(LibraryTeam? a, LibraryTeam? b)
    {
        if (a is null || b is null)
        {
            return a is null && b is null;
        }

        return a.StartDelaySeconds == b.StartDelaySeconds
            && a.StartOrder.SequenceEqual(b.StartOrder, StringComparer.OrdinalIgnoreCase);
    }
}
