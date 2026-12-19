namespace HyperVmware.Library;

/// <summary>
/// One folder of the library. Folders are only in the library of this application. Hyper-V does not know them.
/// </summary>
public sealed class LibraryFolder
{
    /// <summary>The identifier of the folder. It does not change when the folder gets a new name or a new parent.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>The display name of the folder.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The identifier of the parent folder. Null when the folder is at the top level, below the host.</summary>
    public string? ParentId { get; set; }

    /// <summary>
    /// The team settings of the folder, or null when the folder is not a team. A team powers on and
    /// powers off all its virtual machines together, as a team in VMware Workstation.
    /// </summary>
    public LibraryTeam? Team { get; set; }
}

/// <summary>
/// The library data of one virtual machine: its folder, its tags and its template mode.
/// </summary>
public sealed class LibraryEntry
{
    /// <summary>The identifier of the folder that holds the virtual machine. Null for the top level.</summary>
    public string? FolderId { get; set; }

    /// <summary>The tags of the virtual machine, in sort order. Each tag is unique when case is ignored.</summary>
    public List<string> Tags { get; set; } = new();

    /// <summary>
    /// True when template mode is on. A template is the parent of linked clones. The application then blocks
    /// the operations that change or remove the disks that the clones use. See <c>Manage/VmTemplateRules</c>.
    /// </summary>
    public bool IsTemplate { get; set; }

    /// <summary>True when the entry has no data, so that the library does not need to keep it.</summary>
    internal bool IsEmpty => FolderId is null && Tags.Count == 0 && !IsTemplate;

    /// <summary>
    /// Copies the entry.
    /// </summary>
    /// <returns>A new entry with the same values. Changes to it do not change this entry.</returns>
    internal LibraryEntry Clone() => new() { FolderId = FolderId, Tags = Tags.ToList(), IsTemplate = IsTemplate };
}

/// <summary>
/// The library data of one host, in the form that the store writes to the disk.
/// </summary>
public sealed class LibraryData
{
    /// <summary>The version of the data format. Version 1 is the first version.</summary>
    public int Version { get; set; } = 1;

    /// <summary>All the folders, in no specified order.</summary>
    public List<LibraryFolder> Folders { get; set; } = new();

    /// <summary>The library data of each virtual machine, by virtual machine GUID.</summary>
    public Dictionary<string, LibraryEntry> VirtualMachines { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// The error that a library operation gives when the user input is not correct,
/// for example a folder name that is already in use. The message tells the user the cause.
/// </summary>
public sealed class LibraryException : Exception
{
    /// <summary>
    /// Makes the error.
    /// </summary>
    /// <param name="message">The text for the user.</param>
    public LibraryException(string message)
        : base(message)
    {
    }
}
