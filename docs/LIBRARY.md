# Library: Folders, Tags and Search

This document is written in ASD-STE100 Simplified Technical English.

The library pane is at the left side of the main window. It shows the host, the folders, the virtual machines and the tags in a tree. Hyper-V does not have folders or tags. The application keeps them on this computer. A folder can also be a team, which powers on and powers off its virtual machines together. See [TEAMS.md](TEAMS.md).

## 1. Procedures

### 1.1 Make a folder

1. Right-click the host or a folder in the library, then click New Folder. You can also click the folder button in the library header, or File > New Folder.
2. Type the name, then click OK.

The new folder goes into the folder that you right-clicked. From the header button, it goes into the selected folder. If the parent has a folder with the same name, the application adds a number, for example "Lab (2)".

### 1.2 Move a virtual machine to a folder

Do one of these steps:

- Drag the virtual machine from the library or from the Home list to a folder or to the host.
- Right-click the virtual machine, click Move to Folder, then click the folder. A check mark shows the current folder.
- Select the virtual machine, then click VM > Move to Folder.

To move a virtual machine to the top level, move it to the host.

### 1.3 Move, rename or delete a folder

- To move a folder, drag it to another folder or to the host. You cannot move a folder into one of its subfolders.
- To rename a folder, right-click it and click Rename, or select it and push F2. Two folders in the same parent cannot have the same name.
- To delete a folder, right-click it and click Delete Folder, or select it and push Delete. Its subfolders and virtual machines move to the parent folder. The virtual machines on the host do not change.

### 1.4 Give tags to a virtual machine

Do one of these steps:

- Right-click the virtual machine, then click Edit Tags. Type the tags with a comma between them, for example `prod, web`.
- Click "Edit tags..." on the tab of the virtual machine, or click VM > Edit Tags.
- Drag the virtual machine to a tag in the "Tags" node. The virtual machine gets that tag.

To remove a tag, delete it from the text in the Edit Tags dialog.

Rules for tags:

- Case is ignored: "Web" and "web" are the same tag.
- A tag has a maximum of 40 characters.
- Commas and semicolons separate tags.

The "Tags" node shows each tag that is in use, with the number of virtual machines that have it. Expand a tag to see its virtual machines. The Home list has a Tags column. The tab of each virtual machine shows its folder and its tags.

### 1.5 Search the library

1. Type in the search box at the top of the library.

The tree shows only the virtual machines that agree with the search, and the folders that hold them. The tree expands all folders with results. Below the box, the library shows the number of results. Push Esc or click the X button to clear the search. Then the folders go back to their old expanded state.

Without a field name, a term finds a virtual machine when its name, notes, tags or folder path contain the text. A virtual machine must agree with all the terms. Case is ignored.

| Term | Finds the virtual machines that |
|---|---|
| `web` | have "web" in the name, notes, a tag or the folder path. |
| `"web server"` | have the two words together. Quotes keep the spaces. |
| `name:web` | have "web" in the name. |
| `tag:prod` | have a tag that starts with "prod". |
| `folder:lab` or `in:lab` | have "lab" in the folder path, for example "Lab / Web". |
| `notes:backup` | have "backup" in the notes. |
| `is:on` or `state:on` | have the power state. The values are `on` (or `running`), `off` (or `stopped`), `suspended` (or `saved`), `paused` and `busy` (the state changes). The start of a value is sufficient, for example `is:sus`. |
| `-term` | do not agree with the term, for example `-tag:test` or `-is:off`. |

Example: `tag:windows -is:off` finds the virtual machines with a "windows" tag that are not off.

## 2. Data storage

The application writes the library of each host to `%LOCALAPPDATA%\HyperVmware\Library\<host>.json`. The file keeps:

- Each folder: identifier, name and parent.
- Each virtual machine with a folder or tags: the virtual machine GUID, the folder identifier and the tags.

The application writes the file after each change. It writes a temporary file first, then replaces the old file. If the file is not good JSON, the library starts empty.

Each user and each computer has a different library. In demo mode (`--demo`), the library has sample folders and tags in memory only. The application does not write a file.

When a virtual machine is removed from the host, its library data stays in the file. If a virtual machine with the same GUID comes back (for example, after an import that keeps the identifier), it goes back to its folder.

## 3. Design

| Class | Function |
|---|---|
| `Library/VmLibrary` | The folder tree and the folder and tags of each virtual machine. It keeps the rules: unique sibling names, no loops, and references to missing folders go to the top level. It repairs bad data when it loads. It sends `Changed` after each change. |
| `Library/LibraryTags` | Cleans, parses and formats tags. |
| `Library/LibraryQuery` | Parses the search text once into terms, then examines each virtual machine without new allocations. |
| `Library/LibraryLayout<T>` | Applies a query to all virtual machines and gives the visible folders, the virtual machines of each folder, and the virtual machines of each tag. The time is linear in the number of virtual machines plus folders. |
| `Library/CollectionSync` | Changes an `ObservableCollection` to agree with a new list. It keeps the items that stay, so that the tree keeps the selection and the expanded state. When one item changes place (for example after a rename), it sends one move event. |
| `Library/LibraryStore` | `ILibraryStore` with `JsonLibraryStore` (files) and `MemoryLibraryStore` (demo mode and tests). |
| `ViewModels/Library/LibraryNodeViewModel` | The base class of the tree nodes. `ContainerNodeViewModel` (host and folders) accepts dropped virtual machines and folders. `TagNodeViewModel` adds its tag to a dropped virtual machine. Each node gives its own drop rule (`CanDrop`, `Drop`). |
| `ViewModels/Library/LibraryViewModel` | Owns the nodes and the search text. `Sync` runs after each refresh, library change and search change. |
| `Views/LibraryItemStyleSelector` | Selects one tree item style for nodes and one for virtual machines. |
| `MainWindow.Library.cs` | Context menus, keys, and drag and drop. |

The files in `src/HyperVmware/Library` do not use WPF. Thus the unit tests in `tests/HyperVmware.Library.Tests` compile them directly and run on Linux.

### 3.1 Performance

`tools/LibraryBenchmark` makes a synthetic host with 5000 virtual machines, 500 nested folders and random tags. Example results (.NET 8, Release, one core of a cloud VM):

| Operation | Mean time |
|---|---|
| Layout without a search | 2.8 ms |
| Layout with a search (`vm-01`, `tag:prod`, `is:on -tag:dev`, `backup`) | 1.9 ms to 2.5 ms |
| Collection sync, no change | 0.07 ms |
| Collection sync, one item changes place, then back | 2.0 ms |
| Collection sync, reverse all 5000 items, then back | 139 ms |

The refresh runs each 5 seconds, and in a usual refresh no item changes place. A full reverse does not occur in normal use. `ObservableCollection.Move` is linear, so a large reorder is slow in each design that keeps the items.

Run the benchmark: `dotnet run -c Release --project tools/LibraryBenchmark`. Add the number of virtual machines and folders as arguments to change the size.
