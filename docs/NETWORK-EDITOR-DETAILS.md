# Virtual Network Editor: details

This file gives the design of the Virtual Network Editor and the DHCP service. For the procedures, see [NETWORK-EDITOR.md](NETWORK-EDITOR.md).

## 1. Files

| Item | File |
|---|---|
| Switch model, subnet arithmetic, checks, change detection, MAC address range, extensions and teaming rules | `src/HyperVmware.Networking/` |
| DHCP protocol, lease pool, scope server, settings and their checks | `src/HyperVmware.Networking/Dhcp/` |
| DHCP Windows service | `src/HyperVmware.DhcpService/` |
| Service interface and shared checks | `Services/INetworkService.cs`, `Services/NetworkServiceBase.cs` |
| WMI service | `Services/WmiNetworkService.cs` (switches and ports), `Services/WmiNetworkService.Host.cs` (MAC range, extensions, teaming) |
| DHCP configuration store | `Services/IDhcpConfigStore.cs` (interface and in-memory store), `Services/LocalDhcpConfigStore.cs` (file and service control) |
| Demo service | `Services/DemoNetworkService.cs` (in memory, with `--demo`) |
| View models | `ViewModels/Network/` |
| Windows | `Views/NetworkEditorWindow.xaml`, `Views/NatSettingsDialog.xaml`, `Views/DhcpSettingsDialog.xaml`, `Views/MacAddressRangeDialog.xaml` |
| Unit tests | `tests/HyperVmware.Networking.Tests/` (Linux and Windows, without WPF), `tests/HyperVmware.Tests/NetworkEditorHostTests.cs` (view models with the demo service) |
| Benchmarks | `bench/HyperVmware.Benchmarks/DhcpBenchmarks.cs` |

## 2. Change detection

`SwitchDiff.Compare` gives the parts of a switch that changed as flags. `WmiNetworkService` uses these flags to do only the necessary WMI calls. The editor uses the same method to show the "Changed" status.

| Flag | Operation |
|---|---|
| `Ports` | Changes the external port of a switch that is not a team. The service removes the old port, then adds the new port. |
| `Team` | Changes the members or the load balancing of a SET switch. The service adds the new members first, then removes the old members. Thus, the switch always has a connection. |
| `Extensions` | Turns extensions off, then on (`RequestStateChange`), then writes `ExtensionOrder`. |
| `Dhcp` | Writes the DHCP configuration file. The WMI calls do not use this flag. |
| `CreationOnly` | SR-IOV, bandwidth mode and SET on or off. The editor tells you to remove the switch and make it again. |

`NetworkServiceBase` does the checks and the DHCP store work for the WMI service and the demo service. The two services implement only the host calls.

## 3. Host objects

| Setting | WMI object |
|---|---|
| MAC address range | `Msvm_VirtualSystemManagementServiceSettingData.MinimumMacAddress` and `MaximumMacAddress`, written with `ModifyServiceSettings`. |
| SET | `Msvm_VirtualEthernetSwitchSettingData.TeamingEnabled`, one external port for each member, and `Msvm_VirtualEthernetSwitchNicTeamingSettingData.LoadBalancingAlgorithm` (4 Hyper-V Port, 5 Dynamic). |
| Extensions | `Msvm_EthernetSwitchExtension` (type, state) and `Msvm_VirtualEthernetSwitchSettingData.ExtensionOrder`. |

The editor reads the WMI schema once to find if the host supports SET and extensions. If not, it disables the controls and shows the reason.

## 4. DHCP service

Hyper-V has no DHCP service. `HyperVmware.DhcpService.exe` is a small Windows service ("Hyper-VMware DHCP Service") that the release package includes. It is a trimmed single file.

| Item | Value |
|---|---|
| Configuration | `%ProgramData%\Hyper-VMware\DHCP\dhcp.json`. The editor writes it. The service reads it again when it changes. |
| Leases | `leases.json` in the same folder. The service writes it every 30 seconds and when it stops. A restart keeps the leases. |
| Log | `service.log` in the same folder. The service starts a new log at 1 MB. |
| Sockets | One UDP socket on port 67 for each scope, bound to the host address of the switch. Thus, the service answers only on the virtual networks and not on the physical network. |
| Firewall | The editor adds the inbound rule "Hyper-VMware DHCP Service (UDP 67)". |
| Install | The editor uses `sc.exe` to make, update, start and stop the service. The service starts automatically with Windows. |
| Test mode | `HyperVmware.DhcpService.exe console` runs the service in a console window. |

The service implements DHCPDISCOVER, DHCPREQUEST (selecting, init-reboot, renewing and rebinding), DHCPDECLINE, DHCPRELEASE and DHCPINFORM (RFC 2131). It ignores relayed messages. Each reply has the subnet mask, the broadcast address, the router, the DNS servers, the domain name, the lease times (T1 at 50 %, T2 at 87.5 %) and the custom options. The service encodes the static options one time for each scope.

For a NAT network, the defaults are: the upper half of the subnet, the host address as the router, and the DNS servers of the host. The service reads the host DNS servers again every 30 seconds.

A reservation gives a fixed address and an optional host name (option 12) to one MAC address. Custom options accept text, addresses, numbers, a boolean or hex bytes. The editor does not accept the codes that the service sets itself.

## 5. Benchmarks

The lease pool uses a bitmap of free addresses and a cursor. The benchmark compares it with a scan over a `HashSet` of used addresses. Each run fills the full range. Short job, .NET 8, Linux, 4 cores:

| Range size | Bitmap | HashSet scan | Ratio |
|---|---|---|---|
| 254 | 11.5 µs | 101.7 µs | 8.9 |
| 4,094 | 266 µs | 23.6 ms | 88 |
| 16,382 | 847 µs | 373 ms | 440 |

One DHCPDISCOVER to DHCPOFFER takes approximately 0.3 µs and does not change with the range size.

`Ipv4Subnet` parses IPv4 text with a strict parser. It does not accept short forms (for example "10.1") or leading zeros. In a synthetic test with 2,000,000 addresses, it was approximately 1.5 times faster than `IPAddress.TryParse`.

To run the benchmarks:

```
dotnet run -c Release --project bench/HyperVmware.Benchmarks -- --filter *Dhcp*
```
