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
| `src/HyperVmware/Services` | Hypervisor access: `IHyperVService`, `WmiHyperVService`, `DemoHyperVService`, `HostConnection` and `WmiHost` (shared WMI connection, query and job functions). Guest Additions: `IGuestAdditionsService`, `GuestAdditionsServiceBase`, `WmiGuestAdditionsService` and `DemoGuestAdditionsService`. |
| `src/HyperVmware/ViewModels` | `MainViewModel`, `VmItemViewModel`, `HomeTabViewModel` and the MVVM helpers. |
| `src/HyperVmware/Views` | Dialogs, for example `ConnectDialog`. |
| `src/HyperVmware/Converters` | WPF value converters. |
| `src/HyperVmware/Themes` | `Workstation.xaml`: colors and styles. |
| `src/HyperVmware.GuestAdditions` | `GuestAdditionsImage`: writes the Guest Additions ISO image. This library does not need Windows. |
| `guest-additions` | The guest installers. They go into the ISO image. |
| `tests/HyperVmware.GuestAdditions.Tests` | Tests for the ISO image. |
| `tools/GuestAdditionsIso` | Command-line tool that writes the ISO image and its checksum. The release workflow uses it. |
| `docs` | Documentation. |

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

## 5. Connection

`WmiHyperVService.ConnectAsync` uses these WMI options:

- Impersonation: `Impersonate`.
- Authentication: `PacketPrivacy` (encrypted).
- Credentials: only for a remote host. WMI does not accept credentials for a local connection.

The service changes WMI errors to `HyperVServiceException`. The message tells the user the cause.

## 6. User interface

| Part | Implementation |
|---|---|
| Library | A `TreeView` with one host node. The node uses a `ListCollectionView` of `VirtualMachines`, so the search filter does not change the Home list. |
| Tabs | A `TabControl` bound to `MainViewModel.Tabs`. Item 0 is `HomeTabViewModel`. Other items are `VmItemViewModel`. Implicit `DataTemplate` items select the content for each type. |
| Home tab | Start tiles and a `ListView` with a `GridView`. |
| Virtual machine tab | A summary page: actions, devices, description, console area and details. |

## 7. Add a new hypervisor function

1. Add the method to `IHyperVService`.
2. Add the method to `WmiHyperVService` and to `DemoHyperVService`.
3. Add a command to `MainViewModel` or `VmItemViewModel`.
4. Bind the command in `MainWindow.xaml`.

## 8. Guest Additions

The command VM > Install Guest Additions puts the Hyper-VMware Guest Additions CD into the DVD drive of a virtual machine. `GuestAdditionsViewModel` holds the command. `App` gives it the service factory and a `MessageBoxPrompt` (`IUserPrompt`). For the details, see [GUEST-ADDITIONS.md](GUEST-ADDITIONS.md).

## 9. Build check

| Workflow | Runs | Work |
|---|---|---|
| `build.yml` | Each push and pull request | Builds the solution on Windows. A push to main also runs all tests. |
| `guest-additions.yml` | Pull requests that change the Guest Additions, and each push to main | Runs the ISO tests, the ISO tool, ShellCheck and PSScriptAnalyzer. |
| `release.yml` | Each published release, or by hand | Writes the Guest Additions ISO and its checksum, and attaches them to the release. |
