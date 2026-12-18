# Hyper-V Settings (host settings)

The Hyper-V Settings dialog changes the settings of one Hyper-V host. It has the server settings of Hyper-V Settings in Hyper-V Manager, with the look of the Virtual Machine Settings dialog.

## 1. Open the dialog

Use one of these procedures:

- Click Edit > Hyper-V Settings. The dialog opens for the host of the selected virtual machine or library node.
- Right-click a host node in the library, then click Hyper-V Settings.
- In the Migrate dialog, click Turn On Live Migration. See section 4.

The host must be connected. Click OK to apply the changes and close the dialog. Click Apply to apply the changes and keep the dialog open. Click Cancel to close the dialog without a change.

## 2. Pages

| Page | Setting | Default of a new host |
|---|---|---|
| Virtual Hard Disks | The default folder for new virtual hard disks. | C:\ProgramData\Microsoft\Windows\Virtual Hard Disks |
| Virtual Machines | The default folder for the configuration files of new virtual machines. | C:\ProgramData\Microsoft\Windows\Hyper-V |
| NUMA Spanning | Lets a virtual machine use the memory and processors of more than one NUMA node. | Allowed |
| Live Migrations | Live migration on or off, the number of simultaneous live migrations, the networks, the authentication protocol and the performance option. | Off |
| Storage Migrations | The number of simultaneous storage migrations. | 2 |
| Enhanced Session Mode Policy | Lets the consoles use enhanced session mode (clipboard, drives, audio and screen size). | Not allowed on Windows Server, allowed on Windows 10 and 11 |

Each folder is a path on the host. For a remote host, type the path. The Browse button works only for this computer. When the folder is not on the host, the application makes it when you apply the change.

## 3. Live Migrations page

| Setting | Values |
|---|---|
| Enable incoming and outgoing live migrations | On or off. A move to a different host needs live migration on both hosts, also when the virtual machine is off. |
| Simultaneous live migrations | 1 to 512. |
| Incoming live migrations | "Use any available network", or "Use these IP addresses". For a list, type a subnet (for example 10.0.10.0/24) or one IP address, then click Add. Hyper-V uses the first network in the list first. Use Move Up and Move Down to change the order. |
| Authentication protocol | CredSSP: no more configuration, but you must start each move from a session on the source host. Kerberos: you can start a move from a different computer, but each host needs constrained delegation in Active Directory. |
| Performance options | TCP/IP, Compression (the Hyper-V default) or SMB. |

When live migration is on and "Use these IP addresses" is selected, the list must have at least one network.

## 4. Turn on live migration from the Migrate dialog

When you move a virtual machine to a different host, the Migrate dialog reads the live migration setting of the source host and of the destination host. If the setting is off on one host or on both hosts, the dialog shows a note and the Turn On Live Migration button.

1. Click Turn On Live Migration. The Hyper-V Settings dialog of the first host opens on the Live Migrations page. Live migration is already selected. If the host has no networks for live migration, "Use any available network" is also selected.
2. Examine the settings, then click OK.
3. If live migration is also off on the other host, its dialog opens next. Do step 2 again.

The Migrate dialog reads the settings again. When live migration is on for both hosts, the note goes away. If you click Cancel, the host does not change and the next dialog does not open.

## 5. After a change

- NUMA spanning: restart the Hyper-V Virtual Machine Management service (vmms) on the host. The dialog shows this note after the change.
- All other settings have an effect immediately.

## 6. Troubleshooting

| Message | Cause | Remedy |
|---|---|---|
| "Add at least one network for live migration" | Live migration is on, "Use these IP addresses" is selected, and the list is empty. | Add a network, or select "Use any available network". |
| "The folder ... is not on ... and cannot be made." | The application cannot make the folder on the host. | Make the folder on the host, then apply again. |
| "The change of the Hyper-V settings failed: Access denied" | Your account cannot change the host settings. | Use an account in "Hyper-V Administrators" or "Administrators" on the host. |

## 7. Design

| Part | Function |
|---|---|
| `HostHyperVSettings`, `LiveMigrationSettings`, `MigrationNetwork` (in `Models/HostSettings.cs`) | The settings. `MigrationNetwork.TryParse` reads a subnet or an address. |
| `HostSettingsRules` | The checks, the compare (`HostSettingsChange` flags), the network plan (networks to add and to remove) and the texts. It does not use WPF or WMI. |
| `IHostSettingsService`, `HostSettingsServiceBase` | The base class checks the settings and writes only the groups that changed, in this order: management service, networks, migration service. Thus, the networks are on the host before live migration starts to accept moves. |
| `WmiHostSettingsService` | `Msvm_VirtualSystemManagementServiceSettingData` (`DefaultVirtualHardDiskPath`, `DefaultExternalDataRoot`, `NumaSpanningEnabled`, `EnhancedSessionModeEnabled`) through `Msvm_VirtualSystemManagementService.ModifyServiceSettings`. `Msvm_VirtualSystemMigrationServiceSettingData` (`EnableVirtualSystemMigration`, `AuthenticationType`, `MaximumActiveVirtualSystemMigration`, `MaximumActiveStorageMigration`, `EnableCompression`, `EnableSmbTransport`) through `Msvm_VirtualSystemMigrationService.ModifyServiceSettings`. `Msvm_VirtualSystemMigrationNetworkSettingData` through `AddNetworkSettings` and `RemoveNetworkSettings`. "Use any available network" is the networks 0.0.0.0/0 and ::/0, which agree with all addresses. Networks with only cluster tags are not shown and do not change. |
| `DemoHostSettingsService` | Keeps the settings of each demo host in memory. Each demo host starts with live migration off. |
| `HostSettingsDialogViewModel` | Extends `SettingsDialogViewModelBase<HostHyperVSettings>`, which it shares with `VmSettingsDialogViewModel`: load, validate, apply only when a value changed, then load again and keep the selected page. |
| `HostFolderPageViewModel`, `HostTogglePageViewModel`, `LiveMigrationsPageViewModel`, `StorageMigrationsPageViewModel` | The pages. They extend `SettingsPageBase`, which the pages of the Virtual Machine Settings dialog also extend. One folder page class makes the two folder pages, and one toggle page class makes the NUMA and enhanced session pages. |
| `ILiveMigrationSetup`, `LiveMigrationStatus` | The Migrate dialog uses them to read the setting of both hosts and to open Hyper-V Settings. `MainWindow.LiveMigrationSetup` is the implementation. |

The unit tests are in `tests/HyperVmware.HostSettings.Tests`. They compile the platform-neutral files directly, so they run on Linux and Windows.
