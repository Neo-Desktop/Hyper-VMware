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
| `src/HyperVmware/Services` | Hypervisor access: `IHyperVService`, `WmiHyperVService`, `DemoHyperVService`, `HostConnection` and `WmiHost` (shared WMI connection, query and job functions). `Services/Hosts` has the saved host list, the credential stores and the retry back-off. Guest Additions: `IGuestAdditionsService`, `GuestAdditionsServiceBase`, `WmiGuestAdditionsService` and `DemoGuestAdditionsService`. |
| `src/HyperVmware/ViewModels` | `MainViewModel`, `HostViewModel`, `VmItemViewModel`, `HomeTabViewModel`, `CollectionMerger` and the MVVM helpers. |
| `src/HyperVmware/Consoles` | Live consoles: `VmConsoleBase`, `RdpVmConsole`, `ThumbnailVmConsole`, the console factories and the `.rdp` file builder. |
| `src/HyperVmware/Views` | Dialogs and windows, for example `ConnectDialog`, `RemoteAccessDialog` and `FullScreenWindow`. |
| `src/HyperVmware/Converters` | WPF value converters. |
| `src/HyperVmware/Models/Settings` | The settings records of the settings dialog: `VmHardwareSettings` and its parts. |
| `src/HyperVmware/Services/Settings` | `IVmSettingsService`, `WmiVmSettingsService`, `DemoVmSettingsService` and `VmSettingsChangePlan`. |
| `src/HyperVmware/ViewModels/Settings` | The settings dialog view model, the editor and one view model for each page. |
| `src/HyperVmware/Views/Settings` | `VmSettingsDialog` and the page templates. |
| `tests/HyperVmware.Settings.Tests` | Unit tests for the settings dialog. They compile the WPF-free source files directly, so they run on Windows and Linux. |
| `src/HyperVmware/Themes` | `Workstation.xaml`: colors and styles. |
| `src/HyperVmware/Networking` | Virtual network model and logic without WPF or WMI. See [NETWORK-EDITOR.md](NETWORK-EDITOR.md). |
| `src/HyperVmware.GuestAdditions` | `GuestAdditionsImage`: writes the Guest Additions ISO image. This library does not need Windows. |
| `guest-additions` | The guest installers. They go into the ISO image. |
| `tests/HyperVmware.Tests` | Unit tests (xUnit) for the application. |
| `tests/HyperVmware.Networking.Tests` | Unit tests for `Networking`. They run on Linux and Windows without WPF. |
| `tests/HyperVmware.GuestAdditions.Tests` | Tests for the ISO image. |
| `tools/GuestAdditionsIso` | Command-line tool that writes the ISO image and its checksum. The release workflow uses it. |
| `docs` | Documentation. |
| `tests/HyperVmware.Hosts.Tests` | Unit tests for the multi-host parts that do not need WPF. They run on Windows and Linux. |
| `bench/HyperVmware.Benchmarks` | Synthetic benchmarks. Not in the solution. |
| `tools/Screenshot` | A tool that renders the main window in demo mode to PNG files. Run it on Windows: `dotnet run --project tools/Screenshot -- <folder>`. |

## 3. Data flow

1. `App` reads the command line. It makes a service factory: `DemoHyperVService` with `--demo`, otherwise `WmiHyperVService`.
2. `App` makes `MainViewModel` and `MainWindow`, then calls `MainViewModel.LoadHostsAsync`.
3. `LoadHostsAsync` reads the saved host list, makes one `HostViewModel` for each host, and connects all of them at the same time.
4. A `DispatcherTimer` calls `MainViewModel.RefreshAsync` each 5 seconds. It refreshes all hosts at the same time.
5. Each `HostViewModel` merges its new list into its own `VirtualMachines` with `CollectionMerger`. It updates existing items in place. Thus, the selection and the open tabs stay the same.
6. `MainViewModel` merges the lists of all hosts into its `VirtualMachines` (the Home list).

For the details, see section 11.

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

`HostViewModel.UpdateScreenshotsAsync` runs after each refresh of its host:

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

`HostViewModel.UpdateConsoles` runs after each refresh of its host and when a tab opens. A virtual machine has a console only when it is running and its tab is open. When the console disconnects without an error (for example, the guest restarts), the next refresh connects it again.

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
| Library | A `TreeView` bound to `MainViewModel.Hosts`, with a `HierarchicalDataTemplate` for each host. Each host node uses the `LibraryItems` view (a `ListCollectionView`) of its host, so the search filter does not change the Home list. |
| Tabs | A `TabControl` bound to `MainViewModel.Tabs`. Item 0 is `HomeTabViewModel`. Other items are `VmItemViewModel`. Implicit `DataTemplate` items select the content for each type. |
| Home tab | Start tiles and a `ListView` with a `GridView`. When the list size changes, the Name column gets the width that the other columns do not use. Thus, the list does not scroll horizontally. |
| Virtual machine tab | A summary page: actions, devices, description, console area and details. |

## 7. Add a new hypervisor function

1. Add the method to `IHyperVService`.
2. Add the method to `WmiHyperVService` and to `DemoHyperVService`. The demo service must give sample data, so that the UI works without Hyper-V.
3. Add a command to `MainViewModel` or `VmItemViewModel`. Use the service of the host of the virtual machine (`vm.Host.Service`), or `MainViewModel.Service` (the service of the current host). Do not keep one service for the application.
4. Bind the command in `MainWindow.xaml`.

## 8. Export and import

Export and import use a separate service, `IVmTransferService`, with a WMI and a demo implementation. For the design and the WMI calls, see [EXPORT-IMPORT.md](EXPORT-IMPORT.md#5-design).

## 9. Guest Additions

The command VM > Install Guest Additions puts the Hyper-VMware Guest Additions CD into the DVD drive of a virtual machine. `GuestAdditionsViewModel` holds the command. `App` gives it the service factory and a `MessageBoxPrompt` (`IUserPrompt`). For the details, see [GUEST-ADDITIONS.md](GUEST-ADDITIONS.md).

## 10. Virtual machine settings

The settings dialog has four layers:

| Layer | Class | Function |
|---|---|---|
| Model | `VmHardwareSettings` | Immutable records for all the settings. A device that exists has its WMI path as identifier. A new device has an identifier that starts with `new:`. |
| Plan | `VmSettingsChangePlan` | Compares the read copy and the edited copy. It finds changed sections and added, removed and changed devices by identifier, in linear time. |
| Service | `IVmSettingsService` | `WmiVmSettingsService` reads with one association query (`Msvm_VirtualSystemSettingDataComponent`) and sends only the changes of the plan. `DemoVmSettingsService` keeps the changes in memory. `VmSettingsServiceFactory` selects the service for the connected host. |
| View model | `VmSettingsEditor` and the pages | Each page derives from `SettingsPageViewModel` (or `DevicePageViewModel`, `DrivePageViewModel`). A page validates its values and adds them to a `VmSettingsBuilder`. |

The WMI service uses the WMI connection of `WmiHyperVService`. The service calls the methods of `Msvm_VirtualSystemManagementService` (`ModifySystemSettings`, `ModifyResourceSettings`, `AddResourceSettings`, `RemoveResourceSettings`, `AddFeatureSettings`, `ModifyFeatureSettings`, `RemoveFeatureSettings`), `Msvm_SecurityService.ModifySecuritySettings` and `Msvm_ImageManagementService` (`CreateVirtualHardDisk`, `ResizeVirtualHardDisk`, `GetVirtualHardDiskSettingData`). It waits for each `Msvm_ConcreteJob`. The network adapter port features (VLAN, bandwidth, security, offload) use one table of `PortFeature` entries, so one code path adds, changes and removes all of them.

For the user procedures, see [VM-SETTINGS.md](VM-SETTINGS.md).

## 11. Build check

| Workflow | Runs | Work |
|---|---|---|
| `build.yml` | Each push to main, and each pull request that changes more than documentation | Builds the solution and runs the `HyperVmware.Tests`, `HyperVmware.Settings.Tests` and `HyperVmware.Hosts.Tests` unit tests on Windows. |
| `guest-additions.yml` | Pull requests that change the Guest Additions, and each push to main | Runs the ISO tests, the ISO tool, ShellCheck and PSScriptAnalyzer. |
| `release.yml` | Each published release, or by hand | Writes the Guest Additions ISO and its checksum, and attaches them to the release. |
| `test.yml` | Pull requests that change `src/HyperVmware/Networking` or its tests, and each push to main | Runs the `Networking` unit tests on Linux. |

## 11. Multiple hosts

| Class | Function |
|---|---|
| `HostConnection` | The host name and the credentials. `Key` is the identity of the host in the list: "." for this computer (all local names), else the name in lower case. `ToString` does not show the password. |
| `HostViewModel` | One host. It owns the service, the virtual machines, the screenshots and the consoles of the host. It has a state: Connecting, Connected, Error or Disconnected. |
| `IHostOwner` | The interface that `MainViewModel` gives to each host: open tabs, selection, removed virtual machines and host changes. |
| `MainViewModel` | The host list, the list of all virtual machines, the tabs and the status. `CurrentHost` is the host of the open tab, else of the selected virtual machine, else the selected host node. `Service` and `Connection` come from `CurrentHost`. |
| `CollectionMerger` | The generic list merge. It is O(n) when the order does not change. |
| `RetryBackoff` | The wait before the next try of a failed host: 10 seconds, doubled after each failure, to a maximum of 5 minutes. |
| `HostListStore` | Reads and writes `hosts.json`: host names and user names only. |
| `ICredentialStore` | Keeps passwords. `WindowsCredentialStore` uses the Windows Credential Manager (`CredReadW`, `CredWriteW`, `CredDeleteW`). `MemoryCredentialStore` is for the demo mode and the tests. |

Rules:

- A host refreshes only when it is not busy. Thus, a slow host does not get two reads at the same time. The other hosts do not wait for it.
- When a read fails, the host keeps its virtual machines and its tabs, and goes to the Error state. When the retry wait is complete, the next refresh connects again.
- `MainViewModel.ConnectAsync` adds a new host only when the connection is good. For a host that is in the list, it connects again with the new credentials. If that fails, the host keeps its old connection.
- Each `VmItemViewModel` has a `Host`. A tab, a console and a dialog use the host of their virtual machine.

For the user procedures, the saved data and the benchmark results, see [REMOTE-HOSTS.md](REMOTE-HOSTS.md).
