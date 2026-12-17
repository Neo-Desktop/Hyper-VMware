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
| `src/HyperVmware/Services` | Sharing: `ISharedFoldersService`, `IGuestFileCopyService`, `GuestAgentListener`, `GuestAgentBroker`, `ShareProvisioner` and `WmiVmContext` (WMI code that the virtual machine services share). Hypervisor access: `IHyperVService`, `WmiHyperVService`, `DemoHyperVService`, `HostConnection` and `WmiHost` (shared WMI connection, query and job functions). Guest Additions: `IGuestAdditionsService`, `GuestAdditionsServiceBase`, `WmiGuestAdditionsService` and `DemoGuestAdditionsService`. |
| `src/HyperVmware/ViewModels` | `MainViewModel`, `VmItemViewModel`, `HomeTabViewModel` and the MVVM helpers. `ViewModels/Library` has the library tree view models. |
| `src/HyperVmware/Library` | Library logic without WPF: folders, tags, search, tree layout and the JSON store. See [LIBRARY.md](LIBRARY.md). |
| `tests/HyperVmware.Library.Tests` | Unit tests of `src/HyperVmware/Library`. They run on Linux and Windows. |
| `tools/LibraryBenchmark` | A synthetic load test of the library logic. It is not part of CI. |
| `src/HyperVmware/Consoles` | Live consoles: `VmConsoleBase`, `RdpVmConsole`, `ThumbnailVmConsole`, `RdpClientDriver`, `SeamlessSession`, the console factories and the `.rdp` file builder. |
| `src/HyperVmware/Vnc` | The VNC (RFB) server: `VncServer`, `RfbClientSession`, `VmFrameSource`, `VncAuth`, `RfbPixelFormat`, `KeysymMap`, `VncSettingsStore` and `VncManager`. |
| `tests/HyperVmware.Tests` | xUnit tests. The VNC tests start a real server on the loopback address with the demo services. |
| `src/HyperVmware/Displays` | Platform-neutral display logic: monitor layouts, Remote Desktop endpoints, Unity programs and the display settings store. |
| `src/HyperVmware/Views` | Dialogs and windows, for example `ConnectDialog`, `RemoteAccessDialog` and `FullScreenWindow`. |
| `src/HyperVmware/Converters` | WPF value converters. |
| `src/HyperVmware/Models/Settings` | The settings records of the settings dialog: `VmHardwareSettings` and its parts, for example `SecuritySettings`. |
| `src/HyperVmware/Services/Settings` | `IVmSettingsService`, `WmiVmSettingsService`, `DemoVmSettingsService` and `VmSettingsChangePlan`. |
| `src/HyperVmware/ViewModels/Settings` | The settings dialog view model, the editor and one view model for each page. |
| `src/HyperVmware/Views/Settings` | `VmSettingsDialog` and the page templates. |
| `src/HyperVmware/Themes` | `Workstation.xaml`: colors and styles. |
| `src/HyperVmware.Usb` | USB passthrough over USB/IP, without WPF. See [USB-PASSTHROUGH-DESIGN.md](USB-PASSTHROUGH-DESIGN.md). |
| `src/HyperVmware/Usb`, `ViewModels/Usb` | The USB services of the application and the Removable Devices window. |
| `tests/HyperVmware.Usb.Tests` | Unit tests of `src/HyperVmware.Usb`. Run them with `dotnet run --project tests/HyperVmware.Usb.Tests`. |
| `src/HyperVmware/Networking` | Virtual network model and logic without WPF or WMI. See [NETWORK-EDITOR.md](NETWORK-EDITOR.md). |
| `src/HyperVmware.Sharing` | Shared folders and file copy: settings, the Hyper-V socket address, the guest agent protocol, the received-file writer and the drop planner. This library does not need Windows. |
| `src/HyperVmware.GuestAdditions` | `GuestAdditionsImage`: writes the Guest Additions ISO image. This library does not need Windows. |
| `guest-additions` | The guest installers. They go into the ISO image. |
| `tests/HyperVmware.Tests` | Unit tests (xUnit) for the application. |
| `tests/HyperVmware.Networking.Tests` | Unit tests for `Networking`. They run on Linux and Windows without WPF. |
| `tests/HyperVmware.GuestAdditions.Tests` | Tests for the ISO image. |
| `tests/HyperVmware.Sharing.Tests` | Tests for the sharing library and the guest agents. |
| `tools/SharingBenchmark` | Synthetic benchmarks for the transfer path. |
| `tools/GuestAdditionsIso` | Command-line tool that writes the ISO image and its checksum. The release workflow uses it. |
| `src/HyperVmware.EasyInstall` | The New Virtual Machine logic without Windows dependencies: operating system detection, answer files, the answer disc writer and the creation steps. See [EASY-INSTALL-DETAILS.md](EASY-INSTALL-DETAILS.md). |
| `src/HyperVmware/Services/Provisioning` | `WmiVmProvisioner` and `DemoVmProvisioner`: the Hyper-V operations of the creation steps. |
| `src/HyperVmware/ViewModels/NewVm`, `src/HyperVmware/Views/NewVm` | The New Virtual Machine wizard. |
| `tests/HyperVmware.EasyInstall.Tests` | Tests for the Easy Install library. They run on Linux. |
| `tests/HyperVmware.Display.Tests` | Unit tests for `src/HyperVmware/Displays`. They run on Linux and Windows. |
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
| Library | A `TreeView` bound to `LibraryViewModel.Roots`: the host node with folders and virtual machines, and a "Tags" node. `LibraryViewModel.Sync` changes the tree in place after each refresh, change or search. See [LIBRARY.md](LIBRARY.md). |
| Tabs | A `TabControl` bound to `MainViewModel.Tabs`. Item 0 is `HomeTabViewModel`. Other items are `VmItemViewModel`. Implicit `DataTemplate` items select the content for each type. |
| Home tab | Start tiles and a `ListView` with a `GridView`. When the list size changes, the Name column gets the width that the other columns do not use. Thus, the list does not scroll horizontally. |
| Virtual machine tab | A summary page: actions, devices, description, console area and details. |

## 7. Add a new hypervisor function

1. Add the method to `IHyperVService`.
2. Add the method to `WmiHyperVService` and to `DemoHyperVService`. The demo service must give sample data, so that the UI works without Hyper-V.
3. Add a command to `MainViewModel` or `VmItemViewModel`.
4. Bind the command in `MainWindow.xaml`.

## 8. Export and import

Export and import use a separate service, `IVmTransferService`, with a WMI and a demo implementation. For the design and the WMI calls, see [EXPORT-IMPORT.md](EXPORT-IMPORT.md#5-design).

## 8.1 Clone

Full and linked clones use a separate service, `IVmCloneService`, with a WMI and a demo implementation. The clone and the transfer services share these parts:

| Part | Function |
|---|---|
| `HostOperationServiceBase` | Path checks, progress start and end, error conversion. |
| `Services/Wmi/WmiHostSession` | WMI connections, queries and file operations on the host. |
| `Services/Wmi/WmiPlannedImport` | Planned-system import. `WmiPlannedClone` is a subclass for clones. |
| `Services/Wmi/WmiDiskProvisioner` | `FullCopyDiskProvisioner` (import and full clone) and `DifferencingDiskProvisioner` (linked clone). |
| `OperationDialogViewModelBase` | Runs one long operation with progress, errors and stop. `TransferDialogViewModelBase` and `WizardViewModelBase` are subclasses. |

For the design and the WMI calls, see [CLONE.md](CLONE.md#6-design).

## 9. Guest Additions

The command VM > Install Guest Additions puts the Hyper-VMware Guest Additions CD into the DVD drive of a virtual machine. `GuestAdditionsViewModel` holds the command. `App` gives it the service factory and a `MessageBoxPrompt` (`IUserPrompt`). For the details, see [GUEST-ADDITIONS.md](GUEST-ADDITIONS.md).

## 10. Build check

| Workflow | Runs | Work |
|---|---|---|
| `build.yml` | Each push to main, and each pull request that changes more than documentation | Builds the solution, runs the `HyperVmware.Tests` unit tests on Windows, and uploads demo screenshots. |
| `sharing.yml` | Pull requests that change the sharing library or the guest agents, and each push to main | Runs the sharing tests on Linux (with the Python agent) and Windows (with the PowerShell agent). |
| `guest-additions.yml` | Pull requests that change the Guest Additions, and each push to main | Runs the ISO tests, the ISO tool, ShellCheck and PSScriptAnalyzer. |
| `test.yml` | Pull requests that change `src/HyperVmware/Networking` or its tests, and each push to main | Runs the `Networking` unit tests on Linux. |
| `display-tests.yml` | Pull requests that change `src/HyperVmware/Displays` or its tests, and each push to main | Runs the `Displays` unit tests on Linux. |
| `easy-install.yml` | Pull requests that change `src/HyperVmware.EasyInstall` or its tests, and each push to main | Runs the Easy Install tests on Linux. |
| `library-tests.yml` | Pull requests that change `src/HyperVmware/Library` or its tests, and each push to main | Runs the library unit tests on Linux. |
| `usb.yml` | Pull requests that change `src/HyperVmware.Usb` or its tests, and each push to main | Runs the USB unit tests on Linux. |
| `all-tests.yml` | Called by `nightly.yml` and `release.yml` | Calls all the workflows above. |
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

Snapshots use a separate service, `ISnapshotService`, with a WMI and a demo implementation, and a pure tree and layout class, `SnapshotTree`. The files are in the `Snapshots` subfolders of `Models`, `Services`, `ViewModels` and `Views`. For the design and the WMI calls, see [SNAPSHOTS.md](SNAPSHOTS.md#4-design).
