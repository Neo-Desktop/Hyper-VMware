# Advanced Virtual Machine Settings

This document gives the procedures, the limits and the design of the advanced fields of the "Virtual Machine Settings" dialog: Storage QoS, VLAN modes, bandwidth weight, device naming, protected network, virtual NUMA, video resolution and battery pass-through. For the dialog, see [VM-SETTINGS.md](VM-SETTINGS.md).

## 1. Procedures

### 1.1 Limit the IOPS of a hard disk (Storage QoS)

1. Open the settings and select the hard disk.
2. Under Quality of Service, select "Enable Quality of Service management".
3. Type the minimum IOPS (the reservation) and the maximum IOPS (the limit). 0 means no reservation or no limit.
4. Click OK.

Hyper-V counts IOPS in normalized 8 KB operations. The minimum must not be more than the maximum. You can change the values of a SCSI disk while the virtual machine runs. To remove the limits, clear the check box.

### 1.2 Use a trunk or a private VLAN

1. Select the network adapter, and select "Enable VLAN identification".
2. Select the mode:
   - **Access**: type the VLAN identifier (1 to 4094). This is the mode of the earlier versions.
   - **Trunk**: type the native VLAN and the allowed VLANs, for example `10,20,30-40`. Untagged frames go to the native VLAN.
   - **Private VLAN**: select Isolated, Community or Promiscuous, and type the primary VLAN. An isolated or community port has one secondary VLAN. A promiscuous port has a list of secondary VLANs.
3. Click OK.

The dialog writes a list again in a short form: `12,10,11,30` becomes `10-12,30`. A legacy network adapter supports only access mode.

### 1.3 Set the bandwidth weight, device naming and protected network

On the Network Adapter page:

- **Bandwidth weight** (0 to 100) gives the adapter a part of the bandwidth relative to the other adapters. It applies only when the virtual switch uses the weight bandwidth mode. 0 means the default flow of the switch.
- **Enable device naming** lets the guest see the adapter name, for example in the advanced properties of the adapter in Windows.
- **Protected network** lets a failover cluster move the virtual machine to a different node when the network of this adapter fails. It is on by default.

Device naming and protected network are not available for a legacy network adapter.

### 1.4 Change the virtual NUMA topology

1. Shut down the virtual machine. On the Memory page, clear "Enable dynamic memory". Virtual NUMA is not available with dynamic memory.
2. On the Processors page, under NUMA, type the maximum processors in a NUMA node and the maximum NUMA nodes in a socket. The note under the fields shows the nodes and sockets that the guest sees.
3. On the Memory page, under NUMA, type the maximum memory in a NUMA node.
4. Click OK.

To go back to the values of the host hardware, click "Use Hardware Topology" on each page.

### 1.5 Change the video resolution

1. Shut down the virtual machine.
2. Select Display in the hardware list.
3. Select the mode: the default resolution, all resolutions up to a maximum, or one resolution.
4. For the maximum or the single mode, select or type the resolution, for example `1920 x 1080`.
5. Click OK.

The width is 640 to 7680 pixels and the height is 480 to 4320 pixels. The page shows only when the virtual machine has a synthetic display controller.

### 1.6 Pass through the battery of the host

1. Shut down the virtual machine.
2. Select Battery in the hardware list.
3. Select "Pass through the battery of the host", then click OK.

The guest then shows the battery state of the host, for example on a laptop. The page shows only when the host supports a virtual battery (Windows 10 version 1709 or later, or Windows Server 2016 or later).

## 2. Limits

- Hyper-V accepts the NUMA, display and battery changes only while the virtual machine is off. While it runs, these fields are read-only.
- The NUMA group is not shown when the host does not give its NUMA topology.
- Hyper-V ignores the bandwidth weight when the switch uses the absolute bandwidth mode. Make the switch again in the Virtual Network Editor to change its mode.
- The WMI property names of device naming and protected network are not in the Microsoft class documentation. An older host that does not have them keeps its values, and the dialog does not show an error.

### 2.1 Processor and memory limits

The dialog and the New Virtual Machine wizard read the Windows version of the host and use its limits:

| Host | Generation 2 processors | Generation 2 memory |
|---|---|---|
| Windows Server 2025, Windows 11 version 24H2, or later | 2,048 | 240 TB |
| Windows Server 2022, Windows 11 before version 24H2 | 1,024 | 240 TB |
| Windows Server 2019, Windows Server 2016 | 240 | 12 TB |

The limits of generation 1 are 64 processors and 1 TB on each host. The values are from the Microsoft page [Hyper-V maximum scale limits](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/maximum-scale-limits), which gives them for Windows Server. When the host does not give its version, the dialog uses the newest limits, and Hyper-V refuses a value that is too large.

- Hyper-V does not start a virtual machine with more virtual processors than the host has logical processors. The wizard does not accept such a value.
- The configuration version of the virtual machine can have a lower limit. For more than 1,024 processors, the guest and the virtual NUMA topology must also support the number.

## 3. Troubleshooting

| Message | Cause | Remedy |
|---|---|---|
| "The minimum IOPS cannot be more than the maximum IOPS." | The minimum is more than a maximum that is not 0. | Make the minimum smaller, or set the maximum to 0. |
| "... is not a VLAN identifier or a range." | A list item is not a number from 1 to 4094, or a range is not in the form `first-last`. | Correct the item, for example `30-40`. |
| "A legacy network adapter supports only access mode." | A trunk or private VLAN is selected on a legacy adapter. | Use access mode, or use a synthetic network adapter. |
| "The width must be from 640 to 7680 pixels." | The resolution is out of the range. | Select a resolution from the list. |

## 4. Design

### 4.1 Classes

| Class | Function |
|---|---|
| `SettingsRules/VlanIdList` | Reads and writes VLAN lists. It has no WPF or WMI types. |
| `SettingsRules/SettingsFieldRules` | The validation rules for IOPS, resolution, NUMA, bandwidth weight and VLAN identifiers, and the NUMA node count. It has no WPF or WMI types. |
| `Models/Settings/VmHardwareSettings` | New values: `DriveSettings.MinimumIops` and `MaximumIops`; the VLAN, weight, device naming and protected network values of `NetworkAdapterSettings`; the NUMA values of `ProcessorSettings` and `MemorySettings`; `HostNuma`, `Video` and `Battery`. |
| `VmSettingsChangePlan` | Finds the changes. Drives, adapters, processor and memory changes come from the record compare. `ChangedVideo` and `ChangedBattery` are new. |
| `HardDiskPageViewModel`, `NetworkAdapterPageViewModel`, `ProcessorPageViewModel`, `MemoryPageViewModel` | The new fields. |
| `DisplayPageViewModel`, `BatteryPageViewModel` | The new Display and Battery pages. |

The test project `tests/HyperVmware.SettingsRules.Tests` compiles the `SettingsRules` folder directly and runs on Linux. The page and plan tests are in `tests/HyperVmware.Tests/AdvancedSettingsTests.cs`.

### 4.2 WMI values

| Setting | WMI class and properties |
|---|---|
| Storage QoS | `Msvm_StorageAllocationSettingData`: `IOPSReservation`, `IOPSLimit`. The dialog writes them on the disk media object, with the path change in one `ModifyResourceSettings` call. |
| VLAN | `Msvm_EthernetSwitchPortVlanSettingData`: `OperationMode` (1 access, 2 trunk, 3 private), `AccessVlanId`, `NativeVlanId`, `TrunkVlanIdArray`, `PvlanMode` (1 isolated, 2 community, 3 promiscuous), `PrimaryVlanId`, `SecondaryVlanId`, `SecondaryVlanIdArray`. The values of the other modes are set to 0. |
| Bandwidth weight | `Msvm_EthernetSwitchPortBandwidthSettingData.Weight`. |
| Device naming, protected network | `Msvm_SyntheticEthernetPortSettingData`: `DeviceNamingEnabled`, `ClusterMonitored`. |
| Virtual NUMA | `Msvm_ProcessorSettingData`: `MaxProcessorsPerNumaNode`, `MaxNumaNodesPerSocket`. `Msvm_MemorySettingData`: `MaxMemoryBlocksPerNumaNode`. The host values come from the default objects of these classes (`InstanceID LIKE '%Default'`). |
| Video resolution | `Msvm_SyntheticDisplayControllerSettingData`: `ResolutionType` (2 maximum, 3 single, 4 default), `HorizontalResolution`, `VerticalResolution`. |
| Battery | `Msvm_BatterySettingData`. To pass through the battery, the dialog adds the default object with `AddResourceSettings`. To stop, it removes the object. |

### 4.3 Performance

`VlanIdList.TryParse` marks each identifier in a bit set of 4094 values, then reads the set in order. A simple read adds each identifier to a list and then sorts the list and removes duplicates. Results of `VlanListBenchmarks` in `bench/HyperVmware.Benchmarks` (BenchmarkDotNet short job, .NET 8, Linux x64):

| Input | Bit set | List, sort and distinct | Memory (bit set / list) |
|---|---|---|---|
| Full range `1-4094` | 6.0 µs | 54.1 µs | 12 KB / 141 KB |
| 200 ranges of 10 | 14.7 µs | 34.9 µs | 30 KB / 91 KB |
| 1000 random single identifiers | 31.4 µs | 38.0 µs | 45 KB / 72 KB |

To run the benchmark:

```
dotnet run -c Release --project bench/HyperVmware.Benchmarks -- --filter "*VlanList*" --job short
```
