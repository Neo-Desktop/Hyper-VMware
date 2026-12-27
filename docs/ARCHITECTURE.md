# Hyper-VMware Architecture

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
| `src/HyperVmware/Services` | Sharing: `ISharedFoldersService`, `IGuestFileCopyService`, `GuestAgentListener`, `GuestAgentBroker`, `ShareProvisioner` and `WmiVmContext` (WMI code that the virtual machine services share). `Services/Hosts` has the saved host list, the credential stores and the retry back-off. Hypervisor access: `IHyperVService`, `WmiHyperVService`, `DemoHyperVService`, `HostConnection` and `WmiHost` (shared WMI connection, query and job functions). Guest Additions: `IGuestAdditionsService`, `GuestAdditionsServiceBase`, `WmiGuestAdditionsService` and `DemoGuestAdditionsService`. |
| `src/HyperVmware/ViewModels` | `MainViewModel`, `HostViewModel`, `VmItemViewModel`, `HomeTabViewModel`, `CollectionMerger` and the MVVM helpers. `ViewModels/Library` has the library tree view models. |
| `src/HyperVmware/Library` | Library logic without WPF: folders, tags, search, tree layout, the JSON store, the multiple selection, the group runner and the thumbnail schedule. See [LIBRARY.md](LIBRARY.md), [MULTI-SELECT.md](MULTI-SELECT.md) and [THUMBNAIL-BAR.md](THUMBNAIL-BAR.md). |
| `tests/HyperVmware.Library.Tests` | Unit tests of `src/HyperVmware/Library`. They run on Linux and Windows. |
| `tools/LibraryBenchmark` | A synthetic load test of the library logic. It is not part of CI. |
| `src/HyperVmware/Consoles` | Live consoles: `VmConsoleBase`, `RdpVmConsole`, `ThumbnailVmConsole`, `RdpClientDriver`, `SeamlessSession`, the console factories and the `.rdp` file builder. |
| `src/HyperVmware/Vnc` | The VNC (RFB) server: `VncServer`, `RfbClientSession`, `VmFrameSource`, `VncAuth`, `RfbPixelFormat`, `KeysymMap`, `VncSettingsStore` and `VncManager`. |
| `tests/HyperVmware.Tests` | xUnit tests. The VNC tests start a real server on the loopback address with the demo services. |
| `src/HyperVmware/Displays` | Platform-neutral display logic: monitor layouts, Remote Desktop endpoints, Unity programs and the display settings store. |
| `src/HyperVmware/Views` | Dialogs and windows, for example `ConnectDialog`, `RemoteAccessDialog` and `FullScreenWindow`. |
| `src/HyperVmware/Converters` | WPF value converters. |
| `src/HyperVmware/Models/Settings` | The settings records of the settings dialog: `VmHardwareSettings` and its parts, for example `SecuritySettings`. |
| `src/HyperVmware/Services/HostFiles` | `IHostFileBrowser` and the demo browser: the file list of a remote host. See [REMOTE-HOSTS.md](REMOTE-HOSTS.md#32-browse-the-files-of-a-remote-host). |
| `src/HyperVmware/Services/Settings` | `IVmSettingsService`, `WmiVmSettingsService`, `DemoVmSettingsService` and `VmSettingsChangePlan`. |
| `src/HyperVmware/ViewModels/Settings` | The settings dialog view model, the editor and one view model for each page. |
| `src/HyperVmware/Views/Settings` | `VmSettingsDialog` and the page templates. |
| `src/HyperVmware/Themes` | `Workstation.xaml`: colors and styles. |
| `src/HyperVmware.Usb` | USB passthrough over USB/IP, without WPF. See [USB-PASSTHROUGH-DESIGN.md](USB-PASSTHROUGH-DESIGN.md). |
| `src/HyperVmware/Usb`, `ViewModels/Usb` | The USB services of the application and the Removable Devices window. |
| `tests/HyperVmware.Usb.Tests` | Unit tests of `src/HyperVmware.Usb`. Run them with `dotnet run --project tests/HyperVmware.Usb.Tests`. |
| `src/HyperVmware.Networking` | Virtual network model and logic, the MAC address types, the DHCP server and the Fibre Channel rules, without WPF or WMI. See [NETWORK-EDITOR-DETAILS.md](NETWORK-EDITOR-DETAILS.md) and [VIRTUAL-SAN-DETAILS.md](VIRTUAL-SAN-DETAILS.md). |
| `src/HyperVmware.DhcpService` | The DHCP Windows service for NAT and host-only networks. |
| `src/HyperVmware.Sharing` | Shared folders and file copy: settings, the Hyper-V socket address, the guest agent protocol, the received-file writer and the drop planner. This library does not need Windows. |
| `src/HyperVmware.GuestAdditions` | `GuestAdditionsImage`: writes the Guest Additions ISO image. This library does not need Windows. |
| `guest-additions` | The guest installers. They go into the ISO image. |
| `tests/HyperVmware.Tests` | Unit tests (xUnit) for the application. |
| `tests/HyperVmware.Networking.Tests` | Unit tests for `HyperVmware.Networking` and the DHCP service. They run on Linux and Windows without WPF. |
| `tests/HyperVmware.GuestAdditions.Tests` | Tests for the ISO image. |
| `tests/HyperVmware.Sharing.Tests` | Tests for the sharing library and the guest agents. |
| `tools/SharingBenchmark` | Synthetic benchmarks for the transfer path. |
| `tools/GuestAdditionsIso` | Command-line tool that writes the ISO image and its checksum. The release workflow uses it. |
| `src/HyperVmware.EasyInstall` | The New Virtual Machine logic without Windows dependencies: operating system detection, answer files, the answer disc writer and the creation steps. See [EASY-INSTALL-DETAILS.md](EASY-INSTALL-DETAILS.md). |
| `src/HyperVmware/Services/Provisioning` | `WmiVmProvisioner` and `DemoVmProvisioner`: the Hyper-V operations of the creation steps. |
| `src/HyperVmware/ViewModels/NewVm`, `src/HyperVmware/Views/NewVm` | The New Virtual Machine wizard. |
| `tests/HyperVmware.EasyInstall.Tests` | Tests for the Easy Install library. They run on Linux. |
| `src/HyperVmware.Conversion` | The VMware and OVF import and the OVF export without Windows dependencies: the readers and writers, the disk conversions, the hardware mapping and the steps. See [VMWARE-IMPORT-DETAILS.md](VMWARE-IMPORT-DETAILS.md) and [OVF-EXPORT-DETAILS.md](OVF-EXPORT-DETAILS.md). |
| `tests/HyperVmware.Conversion.Tests` | Tests for the conversion library. They run on Linux and Windows. |
| `tests/HyperVmware.Display.Tests` | Unit tests for `src/HyperVmware/Displays`. They run on Linux and Windows. |
| `docs` | Documentation. |
| `tests/HyperVmware.Hosts.Tests` | Unit tests for the multi-host parts that do not need WPF. They run on Windows and Linux. |
| `src/HyperVmware/Performance` | Platform-neutral performance logic: value history, graphs, scales, text formats and guest address list. See [PERFORMANCE.md](PERFORMANCE.md). |
| `src/HyperVmware/Services/Performance` | `IVmPerformanceService`, `WmiVmPerformanceService` and `DemoVmPerformanceService`. |
| `tests/HyperVmware.Performance.Tests` | Unit tests for `src/HyperVmware/Performance` and the demo performance service. They run on Linux and Windows. |
| `src/HyperVmware/Models/Replication`, `Services/Replication`, `ViewModels/Replication`, `Views/Replication` | Hyper-V Replica. See [REPLICATION-DETAILS.md](REPLICATION-DETAILS.md). |
| `tests/HyperVmware.Replication.Tests` | Unit tests for Hyper-V Replica. They run on Linux and Windows. |
| `bench/HyperVmware.Benchmarks` | Synthetic benchmarks. Not in the solution. |
| `src/HyperVmware/Preferences` | Preferences logic without WPF: `AppPreferences`, `PreferencesStore`, `Hotkeys`, `TrayPolicy` and `VmStateWatcher`. |
| `src/HyperVmware/Services/Updates` | The update check without WPF: `AppVersion`, `ReleaseInfo`, `GitHubReleaseClient`, `UpdatePlanner`, `UpdateService`, `BuildInfo` and `ProjectLinks`. |
| `src/HyperVmware/ViewModels/Preferences`, `src/HyperVmware/Views/Preferences` | The preferences dialog, the Software Updates dialog, the About box and the Keyboard Shortcuts dialog. `Views/TrayIcon.cs` is the notification area icon. |
| `src/HyperVmware/Startup` | The start of the process: `StartupOptions` (the command line, without WPF), `StartupTimeline` (the time of each startup step, for `--startup-trace`), `ProcessElevation` (the start as administrator) and `SessionInstance` (one instance in each Windows session). |
| `tests/HyperVmware.Preferences.Tests` | Unit tests for `Preferences`, `Services/Updates`, `Startup/StartupOptions` and `Startup/StartupTimeline`. They run on Linux and Windows. |
| `src/HyperVmware.Cli` | `hvrun.exe`, the command line tool with the commands of vmrun. `Core` and `Commands` do not use WMI. The project compiles the WMI power, checkpoint, list, clone, delete and guest file services of the application directly, without WPF. See [HVRUN-DETAILS.md](HVRUN-DETAILS.md). |
| `tests/HyperVmware.Cli.Tests` | Unit tests for `hvrun` with a fake host. They run on Linux and Windows. |
| `tools/Screenshot` | A tool that renders the main window in demo mode to PNG files. Run it on Windows: `dotnet run --project tools/Screenshot -- <folder>`. |

## 3. Data flow

1. `Program.Main` reads the command line with `StartupOptions`, before WPF loads. When an instance runs, `SessionInstance` tells it to show its window, and the new process closes. When the process is not elevated and `--no-elevate` and `--demo` are not given, `ProcessElevation` starts the application again as administrator, and the first process closes. Then `Program.Main` shows the WPF `SplashScreen` (`Assets/Splash.png`) and runs `App`.
2. `App` makes a service factory: `DemoHyperVService` with `--demo`, otherwise `WmiHyperVService`. It makes `MainViewModel` and `MainWindow`, then calls `MainViewModel.LoadHostsAsync`. After the first frame of the window, `App` closes the splash screen. When the window is idle, it makes the notification area icon (Windows Forms loads slowly) and runs the automatic update check.
3. `LoadHostsAsync` reads the saved host list, makes one `HostViewModel` for each host, and connects all of them at the same time.
4. A `DispatcherTimer` calls `MainViewModel.RefreshAsync` each 5 seconds. It refreshes all hosts at the same time.
5. Each `HostViewModel` merges its new list into its own `VirtualMachines` with `CollectionMerger`. It updates existing items in place. Thus, the selection and the open tabs stay the same.
6. `MainViewModel` merges the lists of all hosts into its `VirtualMachines` (the Home list).

For the details, see section 16.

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
| `VmConsoleBase` | Abstract base class. It holds the state, the status text and the toolbar commands (Ctrl+Alt+Del, full screen, scale mode, reconnect). The default full-screen mode opens `FullScreenWindow`. |
| `RdpVmConsole` | Hosts the Remote Desktop ActiveX control (`MsRdpClient9NotSafeForScripting`, mstscax.dll) in a `WindowsFormsHost`. It uses the VMConnect protocol: Remote Desktop to port 2179 of the host, PCB = virtual machine GUID, authentication service class "Microsoft Virtual Console Service", CredSSP on, security layer negotiation off. `RdpConsoleSurface` applies the scale mode. Full screen on one monitor uses `RdpFullScreenForm`, and full screen on more than one monitor uses the window of the control. |
| `ThumbnailVmConsole` | Shows one picture each second from `GetVirtualSystemThumbnailImage`. It is read-only. Demo mode uses it, and `RdpConsoleFactory` uses it when the ActiveX control is not registered. |
| `ConsoleViewHost` | Attaches the single view element of a console when the tab content loads, and detaches it when the content unloads. The tab control makes new content each time the user changes tabs. |

The application calls the scriptable members of the ActiveX control through `dynamic` (IDispatch). It calls the non-scriptable members through the `IMsRdpClientNonScriptable3` and `IMsRdpExtendedSettings` declarations in `RdpInterop.cs`. Thus, the build does not need a COM reference or generated interop assemblies. The slot order in `RdpInterop.cs` comes from the mstscax.dll type library.

`HostViewModel.UpdateConsoles` runs after each refresh of its host and when a tab opens. A virtual machine has a console only when it is running and its tab is open. When the console disconnects without an error (for example, the guest restarts), the next refresh connects it again.

`RdpClientDriver` drives one ActiveX control: it sets the properties for an `RdpEndpoint` and an `RdpSessionOptions`, connects, disconnects and reads the state. `RdpVmConsole` and `SeamlessSession` both use it, so the control settings are in one location.

## 4.3 Unity mode and multiple monitors

| Class | Function |
|---|---|
| `SeamlessSession` | Unity mode. An enhanced session (`PCB = <vm id>;EnhancedMode=1`) in RemoteApp mode. It starts the guest shell, so the guest taskbar and windows show on the host desktop. |
| `MonitorLayout` | The host monitors for full screen. `RdpVmConsole` gives them to the guest with `UseMultimon` and the `SelectedMonitors` property of an enhanced session. |
| `VmDisplaySettingsStore` | Keeps the layout and the recent Unity programs of each virtual machine. |

The platform-neutral classes are in `src/HyperVmware/Displays`. The tests are in `tests/HyperVmware.Display.Tests`. For the full design, see [UNITY-AND-MONITORS.md](UNITY-AND-MONITORS.md).

`RemoteConsoleFile` makes an `.rdp` file with `server port:i:2179` and `pcb:s:<vm id>`, so that other computers can connect to the console.

## 4.4 VNC server

The `Vnc` folder holds a VNC (RFB 3.3, 3.7 and 3.8) server. `VncManager` runs one `VncServer` for each virtual machine with VNC access. The server reads the display with `GetVirtualSystemThumbnailImage` and sends input through `Msvm_Keyboard` and `Msvm_SyntheticMouse`. For the classes and the protocol details, see [VNC.md](VNC.md).
## 5. Connection

`WmiHyperVService.ConnectAsync` uses these WMI options:

- Impersonation: `Impersonate`.
- Authentication: `PacketPrivacy` (encrypted).
- Credentials: only for a remote host. WMI does not accept credentials for a local connection.

The service changes WMI errors to `HyperVServiceException`. The message tells the user the cause.

## 6. User interface

| Part | Implementation |
|---|---|
| Library | A `TreeView` bound to `LibraryPaneViewModel.Roots`: for each host, its host node with folders and virtual machines, then its "Tags" node. Each host has its own `LibraryViewModel`. `LibraryViewModel.Sync` changes the tree in place after each refresh, change or search. See [LIBRARY.md](LIBRARY.md) and section 16. |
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

The VMware and OVF import uses the conversion library and the provisioner of the New Virtual Machine wizard. For the design, see [VMWARE-IMPORT-DETAILS.md](VMWARE-IMPORT-DETAILS.md).

The OVF export uses the conversion library and `IVmSettingsService`. For the design, see [OVF-EXPORT-DETAILS.md](OVF-EXPORT-DETAILS.md).

## 8.1 Clone

Full and linked clones use a separate service, `IVmCloneService`, with a WMI and a demo implementation. The clone and the transfer services share these parts:

| Part | Function |
|---|---|
| `HostOperationServiceBase` | Path checks, progress start and end, error conversion. |
| `Services/Wmi/WmiHostSession` | WMI connections, queries and file operations on the host. |
| `Services/Wmi/WmiPlannedImport` | Planned-system import. `WmiPlannedClone` is a subclass for clones. `CopiesSnapshots` and `ReconnectsSwitches` are on only for an import. |
| `Services/Wmi/WmiDiskProvisioner` | `FullCopyDiskProvisioner` (import and full clone) and `DifferencingDiskProvisioner` (linked clone). |
| `OperationDialogViewModelBase` | Runs one long operation with progress, errors and stop. `TransferDialogViewModelBase` and `WizardViewModelBase` are subclasses. |

For the design and the WMI calls, see [CLONE.md](CLONE.md#6-design).

## 9. Guest Additions

The command VM > Install Guest Additions puts the Hyper-VMware Guest Additions CD into the DVD drive of a virtual machine. `GuestAdditionsViewModel` holds the command. `App` gives it the service factory and a `MessageBoxPrompt` (`IUserPrompt`). For the details, see [GUEST-ADDITIONS.md](GUEST-ADDITIONS.md).

## 10. Build check

| Workflow | Runs | Work |
|---|---|---|
| `build.yml` | Each push to main, and each pull request that changes more than documentation | Builds the solution, runs the `HyperVmware.Tests` unit tests on Windows, and uploads demo screenshots. For a pull request, it also uploads the application for win-x64 as the artifact `HyperVmware-pr<number>-win-x64`. GitHub keeps this artifact for 14 days. |
| `sharing.yml` | Pull requests that change the sharing library or the guest agents, and each push to main | Runs the sharing tests on Linux (with the Python agent) and Windows (with the PowerShell agent). |
| `guest-additions.yml` | Pull requests that change the Guest Additions, and each push to main | Runs the ISO tests, the ISO tool, ShellCheck and PSScriptAnalyzer. |
| `test.yml` | Pull requests that change `src/HyperVmware.Networking`, `src/HyperVmware.DhcpService` or their tests, and each push to main | Runs the `Networking` unit tests on Linux. |
| `display-tests.yml` | Pull requests that change `src/HyperVmware/Displays` or its tests, and each push to main | Runs the `Displays` unit tests on Linux. |
| `easy-install.yml` | Pull requests that change `src/HyperVmware.EasyInstall` or its tests, and each push to main | Runs the Easy Install tests on Linux. |
| `conversion.yml` | Pull requests that change `src/HyperVmware.Conversion`, the provisioning code of `src/HyperVmware.EasyInstall`, or the conversion tests, and each push to main | Runs the conversion tests on Linux and Windows. |
| `library-tests.yml` | Pull requests that change `src/HyperVmware/Library` or its tests, and each push to main | Runs the library unit tests on Linux. |
| `manage-tests.yml` | Pull requests that change `src/HyperVmware/Manage` or its tests, and each push to main | Runs the rename and delete rule tests on Linux. |
| `hosts-tests.yml` | Pull requests that change the multi-host logic (`HostConnection`, `Services/Hosts`, `CollectionMerger`) or its tests, and each push to main | Runs the multi-host unit tests on Linux. |
| `usb.yml` | Pull requests that change `src/HyperVmware.Usb` or its tests, and each push to main | Runs the USB unit tests on Linux. |
| `preferences-tests.yml` | Pull requests that change `src/HyperVmware/Preferences`, `Services/Updates`, `Services/AtomicFile.cs` or the tests, and each push to main | Runs the preferences and update check unit tests on Linux. |
| `performance-tests.yml` | Pull requests that change the performance logic (`Performance`, `Services/Performance`, `Models`) or its tests, and each push to main | Runs the performance unit tests on Linux. |
| `all-tests.yml` | Called by `nightly.yml` and `release.yml` | Calls all the test workflows above, `hosts-tests.yml` and `conversion.yml` included. |
| `package.yml` | Called by `nightly.yml` and `release.yml`, pull requests that change the packaging, or by hand | Builds the application zip files and the Guest Additions ISO, and publishes them as a release. |
| `nightly.yml` | Each day at 06:00 UTC when `main` has new commits, or by hand | Replaces the prerelease `nightly`. |
| `release.yml` | Each pushed version tag (`v1.2.0`), or by hand | Publishes the release of the tag. |

For the release process, see [RELEASES.md](RELEASES.md).

## 11. Virtual machine settings

The settings dialog has four layers:

| Layer | Class | Function |
|---|---|---|
| Model | `VmHardwareSettings` | Immutable records for all the settings. A device that exists has its WMI path as identifier. A new device has an identifier that starts with `new:`. |
| Plan | `VmSettingsChangePlan` | Compares the read copy and the edited copy. It finds changed sections and added, removed and changed devices by identifier, in linear time. |
| Service | `IVmSettingsService` | `WmiVmSettingsService` reads with one association query (`Msvm_VirtualSystemSettingDataComponent`) and sends only the changes of the plan. `DemoVmSettingsService` keeps the changes in memory. `VmSettingsServiceFactory` selects the service for the connected host. |
| View model | `VmSettingsEditor` and the pages | Each page derives from `SettingsPageViewModel` (or `DevicePageViewModel`, `DrivePageViewModel`). A page validates its values and adds them to a `VmSettingsBuilder`. |

The WMI service uses the WMI connection of `WmiHyperVService`. The service calls the methods of `Msvm_VirtualSystemManagementService` (`ModifySystemSettings`, `ModifyResourceSettings`, `AddResourceSettings`, `RemoveResourceSettings`, `AddFeatureSettings`, `ModifyFeatureSettings`, `RemoveFeatureSettings`), `Msvm_SecurityService.ModifySecuritySettings` and `Msvm_ImageManagementService` (`CreateVirtualHardDisk`, `ResizeVirtualHardDisk`, `GetVirtualHardDiskSettingData`). It waits for each `Msvm_ConcreteJob`. The network adapter port features (VLAN, bandwidth, security, offload) use one table of `PortFeature` entries, so one code path adds, changes and removes all of them.

The passthrough devices use `Msvm_GpuPartitionSettingData` (GPU-P) and `Msvm_PciExpressSettingData` (DDA). The host lists come from `Msvm_PartitionableGpu` and `Msvm_PciExpress`. A host without these classes gives empty lists. `GpuPartitionPageViewModel` and `PciDevicePageViewModel` derive from `PassthroughDevicePageViewModel`, which locks the page while the virtual machine runs. `VmSettingsBuilder.Build` calls `PassthroughRequirements.Apply`, so that the stop action, the cache types and the MMIO space agree with the devices. The code is in `WmiVmSettingsService.Passthrough.cs` and `PassthroughPages.cs`. For the user procedures, see [GPU-AND-PCI-PASSTHROUGH.md](GPU-AND-PCI-PASSTHROUGH.md).

The limits of processors and memory come from `VmLimits` in `HyperVmware.EasyInstall`. `WmiHostPlatform` reads the Windows build of the host. The settings dialog and the New Virtual Machine wizard use the same class.

For the user procedures, see [VM-SETTINGS.md](VM-SETTINGS.md).

## 12. Encryption and shielding

| Part | Class | Function |
|---|---|---|
| Model | `SecuritySettings`, `KeyProtectorInfo`, `HostGuardianInfo` | The security values of one virtual machine, its key protector and the Host Guardian Service (HGS) client state of the host. `CreateLocalKeyProtector` asks the service for a new key protector. |
| Model | `VmProtection`, `VmProtectionRules` | One rule for the protection level ("Not encrypted", "Encrypted", "Encrypted, restricted (shielded)"). The VM list and the dialog use it. |
| WMI | `WmiHostGuardian` | Uses the HGS client namespace `root\Microsoft\Windows\Hgs`: `MSFT_HgsClientConfiguration.Get`, `MSFT_HgsKeyProtector.ConvertToByRawBytes` and `NewByGuardians`, `MSFT_HgsGuardian.NewByGenerateCertificates`. |
| WMI | `WmiVmSettingsService` | Reads `Msvm_SecuritySettingData` and `Msvm_SecurityService.GetKeyProtector`. Writes with `SetKeyProtector`, then `ModifySecuritySettings`. |
| View model | `SecurityPageViewModel` | The Access Control page. |

`WmiHyperVService` reads `Msvm_SecuritySettingData` once for each refresh, in the same way as the memory settings. A host without the class gives "Not encrypted" for all virtual machines. The HGS calls occur only when the settings dialog opens or applies. For the details, see [VM-ENCRYPTION.md](VM-ENCRYPTION.md).

## 13. Shared folders, drag and drop and file copy

`SharingViewModel` holds the commands VM > Shared Folders and Drag and Drop, VM > Copy Files to Guest and VM > Open Files from Guest, and the drop handler. Files dropped on a WPF part of a tab go through the `FileDrop` behavior. Files dropped on the Remote Desktop console go through `VmConsoleBase.FilesDropped`, because WPF does not get drag events over a Windows Forms control. `App` starts `GuestAgentListener` for the Hyper-V socket connections of the guest agents. For the details, see [SHARING.md](SHARING.md).

## 14. New Virtual Machine wizard

`NewVmWizardViewModel` shows six pages. Each page derives from `WizardPageViewModel` and shows a part of `NewVmDraft`. Finish makes a `NewVmPlan` with an Easy Install answer disc, and gives it to an `IVmProvisioner`. `VmProvisionerBase` holds the order of the creation steps and the clean-up after an error. `WmiVmProvisioner` gives the Hyper-V operations through `WmiHost` and `WmiSession`. `DemoVmProvisioner` gives sample operations for demo mode. `VmProvisionerFactory` selects the provisioner.

The library `HyperVmware.EasyInstall` has no Windows dependencies. It holds the detection, the answer files and the answer disc writer. For the details, see [EASY-INSTALL-DETAILS.md](EASY-INSTALL-DETAILS.md).

## 15. Snapshots

Snapshots use a separate service, `ISnapshotService`, with a WMI and a demo implementation, and a pure tree and layout class, `SnapshotTree`. The files are in the `Snapshots` subfolders of `Models`, `Services`, `ViewModels` and `Views`. For the design and the WMI calls, see [SNAPSHOTS-DETAILS.md](SNAPSHOTS-DETAILS.md).

AutoProtect adds `AutoProtectRules` (pure rules), `AutoProtectScheduler` (a one-minute timer in `App.AutoProtect`) and `AutoProtectSettingsService`, a decorator of `IVmSettingsService` that keeps the AutoProtect settings on this computer. `AutoProtectStore` and `VmDisplaySettingsStore` derive from `VmJsonFileStore<T>`, which keeps one JSON file for each virtual machine.

`PowerOffMonitor` reverts a virtual machine or takes a snapshot when it powers off. It gets the power states from `MainViewModel.Refreshed`. A revert discards data, so the monitor never turns off a virtual machine and asks the user when it did not see the power off.

Resource metering uses the same service shape: `IVmMeteringService`, `VmMeteringServiceBase`, `WmiVmMeteringService` and `DemoVmMeteringService`. `MeteringReportBuilder` joins the rows of four host-wide queries without WMI types. For the design, see [RESOURCE-METERING-DETAILS.md](RESOURCE-METERING-DETAILS.md).

## 16. Multiple hosts

| Class | Function |
|---|---|
| `HostConnection` | The host name and the credentials. `Key` is the identity of the host in the list: "." for this computer (all local names), else the name in lower case. `ToString` does not show the password. |
| `HostViewModel` | One host. It owns the service, the virtual machines, the screenshots, the consoles, the VNC servers and the library (`LibraryViewModel`) of the host. It has a state: Connecting, Connected, Error or Disconnected. |
| `IHostOwner` | The interface that `MainViewModel` gives to each host: open tabs, selection, removed virtual machines and host changes. |
| `MainViewModel` | The host list, the list of all virtual machines, the tabs and the status. `CurrentHost` is the host of the open tab, else of the selected virtual machine, else the selected host node. `Service` and `Connection` come from `CurrentHost`. |
| `LibraryPaneViewModel` | The library pane. It puts the root nodes of all the hosts in one tree, sends the search text to each host library and adds the search results. `For(vm)` and `For(node)` give the library of a virtual machine or a node. |
| `CollectionMerger` | The generic list merge. It is O(n) when the order does not change. |
| `RetryBackoff` | The wait before the next try of a failed host: 10 seconds, doubled after each failure, to a maximum of 5 minutes. |
| `HostListStore` | Reads and writes `hosts.json`: host names and user names only. |
| `ICredentialStore` | Keeps passwords. `WindowsCredentialStore` uses the Windows Credential Manager (`CredReadW`, `CredWriteW`, `CredDeleteW`). `MemoryCredentialStore` is for the demo mode and the tests. |

Rules:

- A host refreshes only when it is not busy. Thus, a slow host does not get two reads at the same time. The other hosts do not wait for it.
- When a read fails, the host keeps its virtual machines and its tabs, and goes to the Error state. When the retry wait is complete, the next refresh connects again.
- `MainViewModel.ConnectAsync` adds a new host only when the connection is good. For a host that is in the list, it connects again with the new credentials. If that fails, the host keeps its old connection.
- Each `VmItemViewModel` has a `Host`. A tab, a console and a dialog use the host of their virtual machine. For a command on a virtual machine, use `MainViewModel.ConnectionFor(vm)`, not `Connection`.
- Folders and tags belong to one host. A folder cannot move to the library of a different host. A virtual machine that is dropped on a different host opens the Migrate dialog (section 18). After the move, `VmLibrary.TransferEntry` gives its tags and folder path to the library of the new host.

For the user procedures, the saved data and the benchmark results, see [REMOTE-HOSTS.md](REMOTE-HOSTS.md).

## 17. Power control

- `VmPowerRules` (in `Models/VmPowerAction.cs`) has the pure rules: which `VmPowerAction` each `VmState` accepts, the main action of the power link and the actions that need a confirmation. The UI and the tests use the same rules.
- `IVmPowerService` has one method, `ChangeStateAsync`. `VmPowerServiceBase` checks the GUID and changes unexpected errors to `HyperVServiceException` through `ServiceGuard`, which `SnapshotServiceBase` also uses.
- `WmiVmPowerService` calls `Msvm_ComputerSystem.RequestStateChange` (2 = running, 3 = off, 6 = saved, 11 = reset). For a shut down of the guest, it calls `Msvm_ShutdownComponent.InitiateShutdown`.
- `DemoVmPowerService` sets the new state in `DemoHyperVService`, so that demo mode shows the change at the next refresh.
- `MainWindow.PowerCommand` is one routed command. Its parameter is the `VmPowerAction`. The toolbar, the VM > Power menu and the power link use it.
- `MainWindow.TargetVms` gives the virtual machines of a power or snapshot command. With a multiple selection, the commands run on all of them through `GroupOperation`. See [MULTI-SELECT.md](MULTI-SELECT.md).

## 18. Preferences, notification area icon and updates

- `AppPreferences` is an immutable record. `PreferencesStore` reads and writes it as JSON. `PreferencesController` (`App.Preferences`) keeps the current record, saves each change and raises `Changed`. The main window applies the hotkeys again on `Changed`.
- `AtomicFile` writes a temporary file and then replaces the old file. `PreferencesStore`, `HostListStore` and `JsonLibraryStore` use it.
- `HotkeyModifiers` has the same values as the WPF `ModifierKeys`, so the platform-neutral code does not need WPF. `Hotkeys.Shortcuts` gives the one shortcut list for the Hotkeys page and Help > Keyboard Shortcuts.
- `TrayPolicy` has the pure rules for the icon and the close button. `TrayIcon` uses a Windows Forms `NotifyIcon`, because WPF has none. Its timer runs each 3 seconds. `VmStateWatcher` compares the states in O(n) and reports only changes between stable states.
- `MainWindow.HideOnClose` decides if the close button hides the window. `MainWindow.ExitApplication` always closes. The application also closes when the Windows session ends.
- `GitHubReleaseClient` reads `GET /repos/{owner}/{repo}/releases` without a sign-in. `UpdatePlanner.Find` is pure: the stable channel compares Semantic Versioning 2.0 versions; the nightly channel also compares the nightly date and commit, and the publication time. A nightly build and a release candidate with the same numbers compare by date.
- The application does not download or replace its own file. The user downloads the zip file in the web browser.

For the user procedures, see [PREFERENCES.md](PREFERENCES.md).

## 19. Migration and teams

- `VmMigrationRules` (in `Models/VmMigration.cs`) has the pure rules: the `VmMigrationMode` for each `VmState`, the checks of `VmMigrationOptions` and the new disk paths. `HostPaths` (in `Services/HostPaths.cs`) has the Windows path rules for paths on a host. `tests/HyperVmware.Migration.Tests` tests them on Linux and Windows.
- `IVmMigrationService` (in `Services/Migration`) has `CheckAsync` and `MigrateAsync`. `VmMigrationServiceBase` extends `HostOperationServiceBase`: it checks the settings and sends the first and last progress values.
- `WmiVmMigrationService` calls `Msvm_VirtualSystemMigrationService.MigrateVirtualSystemToHost` and `CheckVirtualSystemIsMigratableToHost`. `MigrationType` is the `VmMigrationScope` value (32768 = host, 32769 = storage, 32771 = host and storage). For a move of the storage, it changes the data roots of `Msvm_VirtualSystemSettingData` and the `HostResource` of each `Msvm_StorageAllocationSettingData`.
- `DemoVmMigrationService` shows sample progress and calls `DemoHyperVService.Relocate`, so that demo mode shows the virtual machine on the new host.
- `MigrateDialogViewModel` extends `OperationDialogViewModelBase`, as the Export, Import and Clone dialogs do.
- Teams and group power use `LibraryTeam`, `VmLibrary.GetGroupMembers` and `TeamPower` in `src/HyperVmware/Library`. `TeamPower.RunAsync` calls `IVmPowerService` for each member. See [TEAMS.md](TEAMS.md#4-design).

For the procedures, see [MIGRATION.md](MIGRATION.md) and [TEAMS.md](TEAMS.md).

## 20. Rename, delete and the context menu

- `VmManageRules` and `VmDiskCleanupPlan` (in `Manage`) have the pure rules: the states that accept Delete from Disk, the name check, and the choice of the disks to delete. They do not use WPF, so `HyperVmware.Manage.Tests` runs them on Linux.
- `IVmManageService` has `RenameAsync` and `DeleteAsync`. `VmManageServiceBase` checks the arguments through `ServiceGuard`. `WmiVmManageService` and `DemoVmManageService` do the work.
- `MainWindow.RenameVmCommand` and `MainWindow.DeleteVmCommand` are routed commands. The context menu, VM > Manage, the keys F2 and Delete in the library and the Home list, and the tab link use them.
- `RunVmOperationAsync` runs one power, rename or delete operation at a time for each virtual machine, shows the error and refreshes the list.
- `HostServiceCache<T>` keeps the power service, the snapshot service and the metering service of the last host.
- The context menu sets its command target to the clicked item, so that `TargetVm` gives the clicked virtual machine.

For the procedures and the WMI calls, see [MANAGE-VMS.md](MANAGE-VMS.md).

## 21. Live performance and screen capture

- `VmItemViewModel.Performance` (`VmPerformance`) has the CPU, memory, disk and network graphs and the guest data (IP addresses, guest operating system). It is cleared when the virtual machine stops.
- `MainWindow.Performance.cs` reads one sample each 2 seconds for the running virtual machine of the open tab, through `App.GetPerformanceService`. Each host connection keeps one service.
- `MainWindow.CaptureScreenCommand` reads the guest screen at its display resolution and writes a PNG file with `ScreenshotStore.WritePng`.

For the procedures, the WMI sources and the measurements, see [PERFORMANCE.md](PERFORMANCE.md).

## 22. Virtual disk utilities

- `VirtualDiskRules` (in `Models/Disks`) has the pure rules: which disks can be compacted, converted, mounted, resized and merged, the paths of new and parent disks, the 2040 GB limit of VHD, the first proposed conversion and the name of the new file. Each check gives null or the text for the user. The dialog and the services use the same rules.
- `IVirtualDiskService` has `GetInfoAsync`, `GetUseAsync`, `CreateAsync`, `ResizeAsync`, `MergeAsync`, `ReconnectAsync`, `CompactAsync`, `ConvertAsync`, `MountAsync` and `UnmountAsync`. `VirtualDiskServiceBase` checks the path, reads the disk, applies the rules before each change and changes unexpected errors to `HyperVServiceException` through `ServiceGuard`. A subclass does only the host work.
- `WmiVirtualDiskService` uses `Msvm_ImageManagementService`: `GetVirtualHardDiskSettingData` and `GetVirtualHardDiskState` (read), `CompactVirtualHardDisk` (mode 0, full; a VHDX disk is mounted read-only during the operation), `ConvertVirtualHardDisk` (the settings come from `WmiDiskProvisioner.DiskSettings`, which the clone and import code also uses), `CreateVirtualHardDisk`, `ResizeVirtualHardDisk`, `MergeVirtualHardDisk`, `SetParentVirtualHardDisk` and `AttachVirtualHardDisk`. `Msvm_MountedStorageImage.DetachVirtualHardDisk` removes a mounted disk. On this computer, the service finds the new drive letters.
- `VirtualDiskUse` (in `Manage`) finds the virtual machines that use a disk directly or as a parent. It reads each parent one time. The service uses it before a resize and a merge, because these operations damage the child disks of the disk.
- `WmiDiskReader` reads the disk files of all the virtual machines and snapshots, and the parent of a disk. Delete from Disk and the import also use it.
- `DemoVirtualDiskService` keeps sample disk data in memory.
- `DiskUtilitiesViewModel` works for a virtual machine (`DiskOwner`) or for a host. For a virtual machine, it reads the hard disks from `IVmSettingsService`. `NewDiskViewModel` extends `OperationDialogViewModelBase`. To let the virtual machine use a converted disk, it changes the media path of the drive through `IVmSettingsService.ApplyAsync`, so no new write code was necessary.

For the user procedures, see [DISK-UTILITIES.md](DISK-UTILITIES.md).

## 23. Host settings

The Hyper-V Settings dialog changes the default folders, NUMA spanning, live migration, storage migration and the enhanced session mode policy of one host. `IHostSettingsService` (in `Services/HostSettings`) reads and writes the settings. `HostSettingsServiceBase` writes only the groups that changed. `HostSettingsDialogViewModel` and `VmSettingsDialogViewModel` share `SettingsDialogViewModelBase<TSettings>`, and all their pages extend `SettingsPageBase`. The Migrate dialog uses `LiveMigrationStatus` to offer to turn on live migration. For the classes and the WMI calls, see [HOST-SETTINGS.md](HOST-SETTINGS.md#7-design).

## 24. Light and dark themes

- `Themes/Colors.Light.xaml` and `Themes/Colors.Dark.xaml` are the palettes. `Themes/Controls.xaml` styles the standard controls with the palette brushes. `Themes/Workstation.xaml` has the named styles.
- `ThemeManager` puts one palette into the application resources. `WindowsSystemThemeSource` tells it when the Windows app mode changes. All views use the palette brushes with `DynamicResource`, so the colors change in the open windows.
- `StandardMenuPlacement` makes menus open as in other Windows applications: a submenu opens at the right of its item and a menu opens below the left edge of its menu bar item. WPF otherwise opens them to the left when the Windows handedness setting (Tablet PC Settings) is "Right-handed". A menu goes to the other side only at the edge of the screen. `App.OnStartup` applies it.

For the rules for views, see [THEMES.md](THEMES.md).

## 25. Hyper-V Replica

- `VirtualMachine.Replication` has the role, the state and the health. `WmiHyperVService` reads them from the `Msvm_ComputerSystem` objects of the VM list, so no new query runs each 5 seconds.
- `ReplicationRules` (in `Models/Replication`) tells which operation each role and state permits. The services and the dialogs use the same rules.
- `IReplicationService` has the Replica server settings and the operations of one virtual machine. `ReplicationServiceBase` applies the rules and the error wrap; `WmiReplicationService` uses `Msvm_ReplicationService`; `DemoReplicationService` changes `DemoReplicaWorld`, which the demo hosts share.
- `PlannedFailover` does a planned failover across two connected hosts.
- `HostOperationsViewModelBase` runs one host operation at a time with progress and stop. The Replication dialogs and the Virtual Disk Utilities dialog use it.

For the design and the plan, see [REPLICATION-DETAILS.md](REPLICATION-DETAILS.md).
