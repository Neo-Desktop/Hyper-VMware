# Virtual SAN and Fibre Channel Adapters: details

This file gives the design of the Virtual SAN Manager and the Fibre Channel adapter page. For the procedures, see [VIRTUAL-SAN.md](VIRTUAL-SAN.md).

## 1. Files

| Item | File |
|---|---|
| World wide names, address sets and ranges, SAN checks and SAN changes | `src/HyperVmware.Networking/FibreChannel/` |
| Service interface and shared checks | `Services/IVirtualSanService.cs` (`IVirtualSanService`, `VirtualSanServiceBase`) |
| WMI service | `Services/WmiVirtualSanService.cs` |
| Demo service | `Services/DemoVirtualSanService.cs` (in memory, with `--demo`) |
| WMI names and queries that the SAN service and the settings service share | `Services/Settings/WmiFibreChannel.cs` |
| Adapter read and write in the settings service | `Services/Settings/WmiVmSettingsService.FibreChannel.cs` |
| Adapter model | `Models/Settings/FibreChannelSettings.cs` |
| Adapter page | `ViewModels/Settings/FibreChannelPages.cs`, template in `Views/Settings/SettingsPageTemplates.xaml` |
| Virtual SAN Manager | `ViewModels/Storage/VirtualSanManagerViewModel.cs`, `Views/VirtualSanManagerWindow.xaml` |
| Shared window parts of the Virtual Network Editor and the Virtual SAN Manager | `ViewModels/HostToolViewModel.cs`, `Views/HostToolWindow.cs` |
| Unit tests | `tests/HyperVmware.Networking.Tests/FibreChannelTests.cs` (Linux and Windows), `tests/HyperVmware.Tests/FibreChannelSettingsTests.cs` |

## 2. Host objects

The values come from the Hyper-V Fibre Channel sample of Microsoft.

| Item | WMI object |
|---|---|
| Host port | `Msvm_ExternalFcPort` (WWNN, WWPN, IsHyperVCapable). Each port has one `Msvm_VirtualFcSwitch`. The editor finds it through `Msvm_FcEndpoint` with the same WWNN and WWPN. |
| Virtual SAN | `Msvm_ResourcePool` with ResourceType 64764 (0xFCFC) and ResourceSubType "Microsoft:Hyper-V:FibreChannel Connection". PoolID is the SAN name. The host resources are the paths of the virtual Fibre Channel switches. |
| Make, change and remove a SAN | `Msvm_ResourcePoolConfigurationService`: `CreatePool`, `ModifyPoolResources` (ports), `ModifyPoolSettings` (notes) and `DeletePool`. The parent pool is the primordial pool of the same type. |
| Adapter | `Msvm_SyntheticFcPortSettingData` (VirtualPortWWNN, VirtualPortWWPN, SecondaryWWNN, SecondaryWWPN). The template is the default settings of the primordial pool "Microsoft:Hyper-V:Synthetic FibreChannel Port". |
| Connection to a SAN | `Msvm_FcPortAllocationSettingData` with Parent set to the adapter and PoolID set to the SAN name. The template is the default settings of the SAN pool. |
| Name range | `Msvm_VirtualSystemManagementServiceSettingData`: CurrentWWNNAddress, MinimumWWPNAddress and MaximumWWPNAddress, written with `ModifyServiceSettings`. |

When the page has no names (the host has no range), the service calls `GenerateWwpn` with two names and uses the WWNN of the host for both sets.

## 3. Rules

- `VirtualSanServiceBase.ApplySansAsync` checks the list, compares it with the host (`VirtualSanChanges`), then removes, changes and makes SANs in this order. A port that moves to a different SAN is then free when the next step needs it.
- The name is the identifier of a SAN, so a renamed SAN is a removal and an addition. The window lets you type a name only for a new SAN.
- `FcAddressRange.Next` gives the first two free WWPNs from the low end of the range. The names that other virtual machines on the host use, and the names on the other pages of the dialog, are not free. The search stops after two free names, so it reads at most the number of used names plus two.
- The settings dialog sends adapter changes after the PCI devices. A changed SAN removes the old connection and adds a new one.

## 4. Test on a real host

Demo mode tests the pages, the checks and the change order. A host with a Fibre Channel HBA must confirm the WMI calls:

1. Make a SAN with one port, then add a second port.
2. Add a Fibre Channel adapter to a virtual machine that is off. Start the virtual machine and look for the LUN in the guest.
3. Move the adapter to a different SAN.
4. Remove the adapter, then remove the SAN.
