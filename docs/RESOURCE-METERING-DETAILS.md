# Resource Metering: Design

This document gives the design of the resource metering function. For the procedures, see [RESOURCE-METERING.md](RESOURCE-METERING.md).

## 1. Classes

| Class | Function |
|---|---|
| `Metering/VmMeteringReport` | The values of one virtual machine, and `MeteredTraffic` for each remote address range. |
| `Metering/MeteringReportBuilder` | Joins the rows of the WMI queries into one report for each virtual machine. It has no WPF or WMI code. |
| `Metering/MeteringFormat` | Changes the values to texts. The sizes use the same rules as the performance graphs (`PerformanceFormat.Memory`). |
| `Services/Metering/IVmMeteringService` | The operations: read one report, read many reports, turn on or off, and reset. |
| `Services/Metering/VmMeteringServiceBase` | Template method base class. It checks the GUIDs and changes unexpected errors to `HyperVServiceException` through `ServiceGuard`. A read of one virtual machine uses the batched read, so there is one read path. |
| `Services/Metering/WmiVmMeteringService` | The Hyper-V implementation (WMI). |
| `Services/Metering/DemoVmMeteringService` | Gives sample values that grow with the time. The application uses it with `--demo`. |
| `ViewModels/Metering/ResourceMeteringViewModel` | The values, the state text and the commands of the window. It has no WPF code. |
| `Views/Metering/ResourceMeteringDialog` | The window. |

`App.GetMeteringService` keeps the service of the last host in a `HostServiceCache<T>`, as the snapshot service does.

## 2. WMI calls

All the classes are in the namespace `root\virtualization\v2`.

| Operation | WMI |
|---|---|
| Turn on, turn off, reset | `Msvm_MetricService.ControlMetrics` with `Subject` = the `Msvm_ComputerSystem` of the virtual machine, `Definition` = null (all the metrics of the subject) and `MetricCollectionEnabled` = 2 (on), 3 (off) or 4 (reset). |
| State | `Msvm_MetricDefForME`: the link between a managed element and a metric definition. Metering is on when a link of the computer system has `MetricCollectionEnabled` = 2. |
| Values | `Msvm_MetricForME` gives the element of each value. `Msvm_BaseMetricValue` gives the values, and its subclass `Msvm_AggregationMetricValue` gives the time that a value covers (`AggregationDuration`). |
| Network ranges | `Msvm_EthernetSwitchPortAclSettingData` with `Action` = 3 (meter) gives the remote address and the prefix length of each network value. |

`MeteringReportBuilder.Classify` finds the type of a value from words in its name, for example "Average" and "CPU". Thus the "Aggregated" prefix and small differences between Windows versions do not matter. A value of the computer system has priority. When there is none, the values of the devices (for example, each disk) are added.

Before a release, examine the value names on a real host. Use `Get-CimInstance -Namespace root\virtualization\v2 Msvm_AggregationMetricValue | Select ElementName` and compare the names with `ClassifyFindsTheType` in the tests.

## 3. Performance

The window reads the values only when it opens and when the user clicks Refresh. It does not use the 2-second timer of the performance graphs.

A read uses four host-wide queries for all the virtual machines. A read with four queries for each virtual machine needs 400 queries for 100 virtual machines. Each WMI query takes approximately 5 to 50 ms, so the number of queries is the important value.

The join reads the GUID directly from each WMI path, without text allocations, and uses a dictionary with the GUID as the key. Results of `MeteringBenchmarks` in `bench/HyperVmware.Benchmarks` (BenchmarkDotNet short job, .NET 8, Linux x64, 10 values and 4 network rules for each virtual machine, rows in random order):

| Virtual machines | Batched join (4 queries) | One join for each virtual machine (4 × N queries) | Memory, batched |
|---|---|---|---|
| 10 | 33 µs | 36 µs | 42 KB |
| 100 | 378 µs | 387 µs | 390 KB |
| 1,000 | 5.6 ms | 4.0 ms | 3.9 MB |

The CPU time of the join is small for each size. The batched read is faster on a real host because it does not send 4 × N queries. The first version of the join read each GUID with a text copy and used text keys. It took 75 µs for 10 virtual machines and 765 µs for 100 virtual machines, with 3.4 times more memory.

To run the benchmark:

```
dotnet run -c Release --project bench/HyperVmware.Benchmarks -- --filter *Metering*
```

## 4. Tests

`tests/HyperVmware.Metering.Tests` has tests for the value names, the WMI paths, the CIM intervals, the join, the texts, the service base with the demo service and the view model. These tests run on Linux. The WMI service needs a real Hyper-V host. To do a test on a host:

1. Open the Resource Metering window of a running virtual machine and click Turn On. Make sure that `(Get-VM <name>).ResourceMeteringEnabled` is True.
2. After 5 minutes, click Refresh. Compare the values with `Measure-VM <name>`.
3. Click Reset Counters, then Refresh. Make sure that the time is less than 1 minute.
4. Click Turn Off. Make sure that `ResourceMeteringEnabled` is False.
