# Live performance, guest data and screen capture

This document is written in ASD-STE100 Simplified Technical English.

It gives the procedures for the performance graphs, the guest data and the Capture Screen command. It also gives the design of these functions.

## 1. Performance graphs

When a virtual machine is powered on, its summary page shows four graphs in the "Performance" section:

| Graph | Lines | Scale |
|---|---|---|
| CPU | The processor load of all virtual processors | 0 to 100% |
| Memory | The memory that the host gives to the virtual machine | 0 to the startup memory. The scale grows when dynamic memory gives more. |
| Disk | Read (blue) and write (orange) of all virtual hard disks | Rounds up to 1, 2 or 5 times a power of ten. The minimum is 64 KB/s. |
| Network | Received (blue) and sent (orange) of all network adapters | The same as Disk. |

The text at the top right of each graph is the value at the top of the scale. The text below each graph is the newest value.

Each graph shows 60 samples. The application reads one sample each 2 seconds, so a graph shows the last 2 minutes.

The application reads samples only for the virtual machine of the open tab. When you select a different tab, the graphs of the old tab stop. When the virtual machine is not powered on, the graphs are empty.

### 1.1 Graphs in the Home list

The Home tab list has two more columns: "CPU usage" and "Memory usage". For each powered-on virtual machine, a column shows a small graph of the last 2 minutes and the newest value. For other virtual machines, the columns are empty.

While the Home tab is open, the application reads the CPU and the memory of all powered-on virtual machines each 2 seconds. Each host gets one request for all its virtual machines (`GetSummaryInformation` with all the settings paths), so the cost does not grow with the number of virtual machines. The hosts are read at the same time, and a host that fails does not stop the other hosts.

These samples go into the same CPU and memory graphs as the summary page. The disk and network graphs do not change.

## 2. Guest data

The "Virtual Machine Details" list on the summary page shows these items:

| Item | Content |
|---|---|
| IP addresses | The IPv4 addresses, then the IPv6 addresses, that the guest reports. Link-local IPv6 addresses (`fe80::`) and loopback addresses are not shown. You can select and copy the text. |
| Guest OS | The name of the guest operating system, for example "Windows Server 2022 Datacenter". |

The guest gives these items through the Hyper-V data exchange (KVP) integration service. If the guest does not have the integration services, or the service is off, the items show "Not available" and "-".

The application reads the guest data with each fifth sample (each 10 seconds), because it seldom changes.

## 3. Capture Screen

To save a picture of the screen of a virtual machine to a PNG file:

1. Open the tab of the virtual machine, or select it in the Home list.
2. Click VM > Capture Screen. On the console bar, you can also click the camera button.
3. Type a file name, then click Save.

The application reads the picture when you click the command, before the dialog opens. The picture has the current display resolution of the guest. The default file name is the name of the virtual machine and the time, for example `Web 01 2026-12-18 14-05-09.png`. The default folder is your Pictures folder.

The command is available when the virtual machine is powered on, paused or suspended. It is not available for a shielded virtual machine, because the host blocks its screen.

## 4. Design

### 4.1 Classes

| Class | Folder | Work |
|---|---|---|
| `PerformanceHistory` | `src/HyperVmware/Performance` | A ring buffer of fixed size. It does not allocate after construction. |
| `PerformanceGraph` | `src/HyperVmware/Performance` | One or two histories, the scale and the value texts. `Revision` changes after each change. |
| `VmPerformance` | `src/HyperVmware/Performance` | The four graphs and the guest data of one virtual machine. `VmItemViewModel.Performance` holds it. |
| `PerformanceFormat`, `GuestAddressFormat`, `PerfInstanceNames`, `ScreenCaptureNames` | `src/HyperVmware/Performance` | Pure rules for texts, scales, counter instance names and file names. |
| `IVmPerformanceService`, `VmPerformanceServiceBase` | `src/HyperVmware/Services/Performance` | The service contract. The base class checks the GUID and changes errors to `HyperVServiceException` through `ServiceGuard`. |
| `WmiVmPerformanceService` | `src/HyperVmware/Services/Performance` | Reads Hyper-V. See 4.2. |
| `DemoVmPerformanceService` | `src/HyperVmware/Services/Performance` | Gives smooth sample values for demo mode. The values are the same for the same virtual machine and time. |
| `PerformanceGraphView` | `src/HyperVmware/Views` | Draws a `PerformanceGraph`. See 4.3. |
| `MainWindow` (`MainWindow.Performance.cs`) | `src/HyperVmware` | The sample timer (the open virtual machine tab, or all running virtual machines for the Home tab) and `CaptureScreenCommand`. |

The `Performance` folder has no WPF and no WMI dependency. `tests/HyperVmware.Performance.Tests` compiles it directly, so the tests run on Linux and Windows.

### 4.2 WMI data

| Value | Source |
|---|---|
| CPU, memory, guest OS | `Msvm_VirtualSystemManagementService.GetSummaryInformation` with RequestedInformation 101 (ProcessorLoad), 103 (MemoryUsage), 112 (MemoryAvailable) and 106 (GuestOperatingSystem). |
| Disk | `root\cimv2` `Win32_PerfFormattedData_Counters_HyperVVirtualStorageDevice`. The instance name is the disk path with dashes for the separators. The disk paths come from `Msvm_StorageAllocationSettingData` (ResourceType 31) of the virtual machine. |
| Network | `root\cimv2` `Win32_PerfFormattedData_NvspNicStats_HyperVVirtualNetworkAdapter`. The instance name has the GUID of the virtual machine. On old hosts without the GUID, the name must start with the name of the virtual machine and "_". |
| IP addresses | `Msvm_GuestNetworkAdapterConfiguration.IPAddresses`. `WmiGuestAddressSource.ReadAddressTexts` reads them. The USB window uses the same method. |
| Screen capture | `Msvm_VideoHead` gives the resolution (`IVmInputService.GetDisplaySizeAsync`), then `GetVirtualSystemThumbnailImage` gives the picture at that size (`IHyperVService.GetThumbnailAsync`). If the host gives no size, the picture is 1024 x 768. |

The service keeps its two WMI connections, the management service, the settings path of each virtual machine, and the disk paths for 30 seconds. If `root\cimv2` is not available, the disk and network graphs stay at zero and the service tries again after 1 minute. The other graphs continue.

### 4.3 Drawing

`PerformanceGraphView` draws in `OnRender` with one `StreamGeometry` for each series. It keeps its pens and brushes frozen. This costs less than a `Polyline` with a bound point list, because WPF does not make an object for each point. The view listens to `Revision` with `PropertyChangedEventManager` (a weak event), so that a graph does not keep a closed tab alive.

### 4.4 Measurements

Synthetic load on one core of the build container (.NET 8, Release):

| Operation | Time |
|---|---|
| `VmPerformance.Add` (4 graphs, 6 values, new scales) | 0.6 µs for each sample |
| `GuestAddressFormat.Text` (4 addresses) | 2 µs |
| `PerformanceHistory.Add` | 0 bytes allocated |

The sample interval is 2 seconds, so this work is less than 0.001% of one core. The WMI calls on the host are the main cost. For this reason, the application reads only the virtual machine of the open tab, and reads the guest data with each fifth sample only.
