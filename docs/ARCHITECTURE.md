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
| `src/HyperVmware/ViewModels` | `MainViewModel`, `VmItemViewModel`, `HomeTabViewModel` and the MVVM helpers. |
| `src/HyperVmware/Views` | Dialogs, for example `ConnectDialog`. |
| `src/HyperVmware/Converters` | WPF value converters. |
| `src/HyperVmware/Models/Settings` | The settings records of the settings dialog: `VmHardwareSettings` and its parts. |
| `src/HyperVmware/Services/Settings` | `IVmSettingsService`, `WmiVmSettingsService`, `DemoVmSettingsService` and `VmSettingsChangePlan`. |
| `src/HyperVmware/ViewModels/Settings` | The settings dialog view model, the editor and one view model for each page. |
| `src/HyperVmware/Views/Settings` | `VmSettingsDialog` and the page templates. |
| `tests/HyperVmware.Tests` | Unit tests. They compile the WPF-free source files directly, so they run on Windows and Linux. |
| `src/HyperVmware/Themes` | `Workstation.xaml`: colors and styles. |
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

## 8. Build check

The GitHub Actions workflow `.github/workflows/build.yml` builds the solution and runs the unit tests on Windows. It runs for each push to `main`, and for each pull request that changes more than documentation.

## 9. Virtual machine settings

The settings dialog has four layers:

| Layer | Class | Function |
|---|---|---|
| Model | `VmHardwareSettings` | Immutable records for all the settings. A device that exists has its WMI path as identifier. A new device has an identifier that starts with `new:`. |
| Plan | `VmSettingsChangePlan` | Compares the read copy and the edited copy. It finds changed sections and added, removed and changed devices by identifier, in linear time. |
| Service | `IVmSettingsService` | `WmiVmSettingsService` reads with one association query (`Msvm_VirtualSystemSettingDataComponent`) and sends only the changes of the plan. `DemoVmSettingsService` keeps the changes in memory. `VmSettingsServiceFactory` selects the service for the connected host. |
| View model | `VmSettingsEditor` and the pages | Each page derives from `SettingsPageViewModel` (or `DevicePageViewModel`, `DrivePageViewModel`). A page validates its values and adds them to a `VmSettingsBuilder`. |

The WMI service uses the WMI connection of `WmiHyperVService`. The service calls the methods of `Msvm_VirtualSystemManagementService` (`ModifySystemSettings`, `ModifyResourceSettings`, `AddResourceSettings`, `RemoveResourceSettings`, `AddFeatureSettings`, `ModifyFeatureSettings`, `RemoveFeatureSettings`), `Msvm_SecurityService.ModifySecuritySettings` and `Msvm_ImageManagementService` (`CreateVirtualHardDisk`, `ResizeVirtualHardDisk`, `GetVirtualHardDiskSettingData`). It waits for each `Msvm_ConcreteJob`. The network adapter port features (VLAN, bandwidth, security, offload) use one table of `PortFeature` entries, so one code path adds, changes and removes all of them.

For the user procedures, see [VM-SETTINGS.md](VM-SETTINGS.md).
