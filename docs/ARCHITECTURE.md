# Hyper-VMware Architecture

This document is written in ASD-STE100 Simplified Technical English.

## 1. Technology

| Item | Value |
|---|---|
| Language | C# 12 |
| Framework | .NET 8, WPF (`net8.0-windows`) |
| Hyper-V access | WMI, namespace `root\virtualization\v2`, through `System.Management` |
| Pattern | Model-View-ViewModel (MVVM), without third-party libraries |

## 2. Folders

| Folder | Contents |
|---|---|
| `src/HyperVmware/Models` | Data records: `VirtualMachine` and `VmState`. |
| `src/HyperVmware/Services` | Hypervisor access: `IHyperVService`, `WmiHyperVService`, `DemoHyperVService` and `HostConnection`. |
| `src/HyperVmware/ViewModels` | `MainViewModel`, `VmItemViewModel`, `HomeTabViewModel` and the MVVM helpers. `ViewModels/Library` has the library tree view models. |
| `src/HyperVmware/Library` | Library logic without WPF: folders, tags, search, tree layout and the JSON store. See [LIBRARY.md](LIBRARY.md). |
| `tests/HyperVmware.Library.Tests` | Unit tests of `src/HyperVmware/Library`. They run on Linux and Windows. |
| `tools/LibraryBenchmark` | A synthetic load test of the library logic. It is not part of CI. |
| `src/HyperVmware/Consoles` | Live consoles: `VmConsoleBase`, `RdpVmConsole`, `ThumbnailVmConsole`, the console factories and the `.rdp` file builder. |
| `src/HyperVmware/Views` | Dialogs and windows, for example `ConnectDialog`, `RemoteAccessDialog` and `FullScreenWindow`. |
| `src/HyperVmware/Converters` | WPF value converters. |
| `src/HyperVmware/Themes` | `Workstation.xaml`: colors and styles. |
| `docs` | Documentation. |
| `tools/Screenshot` | A tool that renders the main window in demo mode to PNG files. Run it on Windows: `dotnet run --project tools/Screenshot -- <folder>`. |

## 3. Data flow

1. `App` reads the command line. It makes a service factory: `DemoHyperVService` with `--demo`, otherwise `WmiHyperVService`.
2. `App` makes `MainViewModel` and `MainWindow`, then calls `MainViewModel.ConnectAsync`.
3. `MainViewModel.ConnectAsync` makes a service, connects, and reads the first list. If a step fails, the old connection stays.
4. A `DispatcherTimer` calls `MainViewModel.RefreshAsync` each 5 seconds.
5. `MainViewModel.ApplyList` merges the new list into `VirtualMachines`. It updates existing items in place. Thus, the selection and the open tabs stay the same.

## 4. WMI queries

`WmiHyperVService.GetVirtualMachinesAsync` does four queries on a background thread:

| Query | Data |
|---|---|
| `Msvm_ComputerSystem` | Name (GUID), display name, `EnabledState`, `OnTimeInMilliseconds`, `HealthState`. The host is also in this class. The service ignores each item that does not have a GUID name. |
| `Msvm_VirtualSystemSettingData` with `VirtualSystemType = 'Microsoft:Hyper-V:System:Realized'` | Generation (from `VirtualSystemSubType`), configuration version and notes. |
| `Msvm_MemorySettingData` | Startup memory (`VirtualQuantity`, MB) and dynamic memory. |
| `Msvm_ProcessorSettingData` | Number of virtual processors (`VirtualQuantity`). |

The service connects the settings to a virtual machine with the `InstanceID` value. The form is `Microsoft:<GUID>\<resource>`. For the running configuration, `<GUID>` is the virtual machine GUID. For a snapshot, `<GUID>` is the snapshot GUID. Thus, the service ignores snapshot settings.

### 4.1 Desktop screenshots

`WmiHyperVService.GetThumbnailAsync` calls `Msvm_VirtualSystemManagementService.GetVirtualSystemThumbnailImage` with the realized `Msvm_VirtualSystemSettingData` of the virtual machine. The result is raw RGB 565 pixels. `ScreenshotStore.ToBitmap` changes them to a WPF `Bgr565` bitmap.

`MainViewModel.UpdateScreenshotsAsync` runs after each refresh:

| State | Action |
|---|---|
| Suspended (saved) or paused | Show the screenshot. At startup, read the file from the disk. When the state changes to suspended or paused, get a new picture from the host. If the host gives no picture, use the last live picture. Write the picture to the disk. |
| Running, saving or pausing | Show no screenshot. For a virtual machine that is open or selected, keep a live picture in memory each 15 seconds. During saving or pausing, get a live picture at each refresh. |
| Off | Show no screenshot. Delete the file. |

`ScreenshotStore` keeps the files in `%LOCALAPPDATA%\HyperVmware\Screenshots\<host>\<vm id>.png`.

## 4.2 Live console

| Class | Function |
|---|---|
| `VmConsoleBase` | Abstract base class. It holds the state, the status text and the toolbar commands (Ctrl+Alt+Del, full screen, fit or real size, reconnect). The default full-screen mode opens `FullScreenWindow`. |
| `RdpVmConsole` | Hosts the Remote Desktop ActiveX control (`MsRdpClient9NotSafeForScripting`, mstscax.dll) in a `WindowsFormsHost`. It uses the VMConnect protocol: Remote Desktop to port 2179 of the host, PCB = virtual machine GUID, authentication service class "Microsoft Virtual Console Service", CredSSP on, security layer negotiation off. It uses the control's own full-screen mode. |
| `ThumbnailVmConsole` | Shows one picture each second from `GetVirtualSystemThumbnailImage`. It is read-only. Demo mode uses it, and `RdpConsoleFactory` uses it when the ActiveX control is not registered. |
| `ConsoleViewHost` | Attaches the single view element of a console when the tab content loads, and detaches it when the content unloads. The tab control makes new content each time the user changes tabs. |

The application calls the scriptable members of the ActiveX control through `dynamic` (IDispatch). It calls the non-scriptable members through the `IMsRdpClientNonScriptable3` and `IMsRdpExtendedSettings` declarations in `RdpInterop.cs`. Thus, the build does not need a COM reference or generated interop assemblies. The slot order in `RdpInterop.cs` comes from the mstscax.dll type library.

`MainViewModel.UpdateConsoles` runs after each refresh and when a tab opens. A virtual machine has a console only when it is running and its tab is open. When the console disconnects without an error (for example, the guest restarts), the next refresh connects it again.

`RemoteConsoleFile` makes an `.rdp` file with `server port:i:2179` and `pcb:s:<vm id>`, so that other computers can connect to the console.

## 5. Connection

`WmiHyperVService.ConnectAsync` uses these WMI options:

- Impersonation: `Impersonate`.
- Authentication: `PacketPrivacy` (encrypted).
- Credentials: only for a remote host. WMI does not accept credentials for a local connection.

The service changes WMI errors to `HyperVServiceException`. The message tells the user the cause.

## 6. User interface

| Part | Implementation |
|---|---|
| Library | A `TreeView` bound to `LibraryViewModel.Roots`: the host node with folders and virtual machines, and a "Tags" node. `LibraryViewModel.Sync` changes the tree in place after each refresh, change or search. See [LIBRARY.md](LIBRARY.md). |
| Tabs | A `TabControl` bound to `MainViewModel.Tabs`. Item 0 is `HomeTabViewModel`. Other items are `VmItemViewModel`. Implicit `DataTemplate` items select the content for each type. |
| Home tab | Start tiles and a `ListView` with a `GridView`. When the list size changes, the Name column gets the width that the other columns do not use. Thus, the list does not scroll horizontally. |
| Virtual machine tab | A summary page: actions, devices, description, console area and details. |

## 7. Add a new hypervisor function

1. Add the method to `IHyperVService`.
2. Add the method to `WmiHyperVService` and to `DemoHyperVService`. The demo service must give sample data, so that the UI works without Hyper-V.
3. Add a command to `MainViewModel` or `VmItemViewModel`.
4. Bind the command in `MainWindow.xaml`.

## 8. Build check

| Workflow | Runs on | Function |
|---|---|---|
| `build.yml` | Windows | Builds the solution and uploads demo screenshots. A pull request skips it when only documentation changes. |
| `library-tests.yml` | Linux | Runs the library unit tests. A pull request runs it only when the library logic or its tests change. |

A push to main runs all workflows.
