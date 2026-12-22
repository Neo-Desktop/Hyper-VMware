# Remote Hosts

This document gives the details of the multi-host function. For the overview, see [USER-GUIDE.md](USER-GUIDE.md) section 4.8 and [ARCHITECTURE.md](ARCHITECTURE.md) section 16.

## 1. Function

Hyper-VMware shows the virtual machines of many Hyper-V hosts in one window, as VMware Workstation does with remote servers. Each host is a node in the library. Each host connects, refreshes and fails independently. A host that is off does not stop or slow the other hosts.

## 2. Host states

| State | Library icon | Function |
|---|---|---|
| Connecting | Gray, with "(Connecting)" | The application connects and reads the first list. |
| Connected | Blue computer | The list refreshes each 5 seconds. |
| Not available | Red warning, with "(Not available)" | The last connection or read failed. The error banner shows the cause and the time of the next try. The virtual machines stay in the library with their last data. |
| Disconnected | Gray plug, with "(Disconnected)" | You disconnected the host. Its virtual machines and tabs are closed. The application does not connect until you click Connect. |

Hold the pointer on a host node to see the user name, the state and the error.

### 2.1 Automatic retry

When a host is not available, the application tries again after 10 seconds. After each failure, the wait doubles, to a maximum of 5 minutes. A good connection sets the wait to 10 seconds again. To try all the hosts immediately, push F5 or click "Try again" on the error banner.

## 3. Host menu

Right-click a host node in the library:

| Command | Function |
|---|---|
| New Folder | Makes a library folder on this host. |
| Connect | Connects to the host again with the saved credentials. |
| Connect As | Opens the "Connect to Server" dialog with the host name and the user name, so that you can type other credentials. If the new credentials fail, a connected host keeps its old connection. |
| Disconnect | Closes the consoles and the tabs of the host and removes its virtual machines from the lists. The host stays in the library. |
| Remove from Library | Asks for confirmation. Then disconnects the host, removes it from the saved list and deletes its saved password. The library folders and tags of the host stay on the disk, so they come back if you add the host again. |

The File menu has "Disconnect from Server" and "Remove Server from Library". These commands use the current host: the host of the open virtual machine tab, else the host of the selected virtual machine, else the selected host node.

You can also remove this computer from the library. To add it again, connect to `localhost`.

## 3.1 Folders, tags and search with more than one host

- Each host has its own folders and tags. The library keeps them in one file for each host (see [LIBRARY.md](LIBRARY.md)).
- Each host node shows its folders and virtual machines. After the host nodes, each host that has tags shows a "Tags" node. When the library has more than one host, the name is "Tags (host name)".
- You cannot move a virtual machine or a folder to a different host. The library does not let you drop it there.
- The search box searches all the hosts. The text under the box gives the total for all the hosts.
- When a host is not connected, its folders stay in the tree without virtual machines.

## 3.2 Browse the files of a remote host

The Browse buttons show the files of the Hyper-V host. For this computer, the Windows file dialog opens. For a remote host, a dialog of the application opens, with the name of the host in its title.

- To open a folder, double-click it, or type its path in the address box and push Enter.
- To see the drives, click the up arrow until the address box is empty.
- To use a network share, type its path in the address box, for example `\\server\iso`.

The dialog reads the host through WMI (`Win32_LogicalDisk`, `Win32_Directory` and `CIM_DataFile`) with the credentials of the connection, so it does not need a file share. It reads one folder at a time. Each query selects by drive and path, so that WMI does not read the whole drive. A network share is different: this computer reads it with your Windows account. The host can have different access rights to the share.

Your account must be an administrator of the host to see all the folders. The dialog does not show protected operating system files.

| Class | Function |
|---|---|
| `IHostFileBrowser` | Lists one folder. `WmiHostFileBrowser` reads the host. `DemoHostFileBrowser` gives sample files. |
| `HostFileDialogViewModel` | The navigation and the checks of the dialog, without WPF. |
| `HostFilePicker` | Opens the Windows dialog or the remote dialog. A window calls `ForHost` one time, and all its Browse buttons then use the correct host. |

## 4. Saved data

| Data | Location | Contents |
|---|---|---|
| Host list | `%LOCALAPPDATA%\HyperVmware\hosts.json` | The host names and the user names, in the library order. No passwords. |
| Passwords | Windows Credential Manager, generic credentials with the name `HyperVmware:<host>` | Only when you select "Remember the password". Windows encrypts them with your logon data. |
| Screenshots | `%LOCALAPPDATA%\HyperVmware\Screenshots\<host>\` | One folder for each host. |
| Library folders and tags | `%LOCALAPPDATA%\HyperVmware\Library\` | One file for each host. |

The application writes the host list when you add or remove a host. It writes a temporary file first, so that a failure does not damage the old list. If the file is damaged, the library starts with this computer only.

If a host has a saved user name but no saved password, the connection at startup uses no password. The host can show "Not available". Use Connect As to type the password.

Demo mode (`--demo`) does not read or write the host list or the Credential Manager.

## 5. Demo mode

In demo mode, each remote host name gives three sample servers with the host name in their names. A host name that starts with `offline` refuses the connection, so that you can see the "Not available" state.

## 6. Requirements on a remote host

- The firewall must let WMI (DCOM, TCP port 135 and the dynamic RPC ports) through. The rule group is "Windows Management Instrumentation (WMI)".
- For the live console, the firewall must let TCP port 2179 through.
- Your account, or the account that you type, must be an administrator or a member of "Hyper-V Administrators" on the host.
- For a host that is not in your domain, use an account on the host, for example `HOST\user`.

## 7. Performance

The library and the Home list use `CollectionMerger` to apply each refresh. The merge keeps the existing items and sends no change events when the order does not change. The first version used `IndexOf` for each item, which is O(n²).

Results of `bench/HyperVmware.Benchmarks` (BenchmarkDotNet short job, .NET 8, Linux x64, 4 cores). Time for one refresh of one host:

| Virtual machines | Refresh | First version | CollectionMerger | Ratio |
|---|---|---|---|---|
| 50 | Same list | 5.9 µs | 3.2 µs | 0.55 |
| 500 | Same list | 125 µs | 32 µs | 0.26 |
| 5,000 | Same list | 7.8 ms | 0.45 ms | 0.06 |
| 50 | 5% added, 5% removed | 8.8 µs | 6.8 µs | 0.77 |
| 500 | 5% added, 5% removed | 205 µs | 145 µs | 0.70 |
| 5,000 | 5% added, 5% removed | 12.1 ms | 7.5 ms | 0.62 |

To run the benchmarks:

```
dotnet run -c Release --project bench/HyperVmware.Benchmarks -- --filter "*" --job short
```

The benchmark project is not in the solution. CI does not build or run it.
