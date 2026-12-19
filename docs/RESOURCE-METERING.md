# Resource Metering

Resource metering collects the processor, memory, disk and network use of a virtual machine over time. Hyper-V keeps the values with the virtual machine. This is the same function as the Hyper-V commands `Measure-VM` and `Enable-VMResourceMetering`. For the design, see [RESOURCE-METERING-DETAILS.md](RESOURCE-METERING-DETAILS.md).

## 1. Open the Resource Metering window

Select a virtual machine and do one of these steps:

- Click VM > Manage > Resource Metering.
- Right-click the virtual machine, then click Manage > Resource Metering.
- Click "Show resource usage..." on the summary page of the virtual machine.

The window reads the values when it opens. To read the values again, click Refresh. The window does not read the values automatically.

## 2. Procedures

### 2.1 Turn on metering

1. Open the Resource Metering window.
2. Click Turn On.

Hyper-V starts to collect the values. Metering continues when the virtual machine is off and when Hyper-VMware does not run.

### 2.2 Read the values

| Value | Meaning |
|---|---|
| Average processor use | The average processor use in MHz since metering started or since the last reset. |
| Average, minimum and maximum memory | The memory that Hyper-V gave to the virtual machine. |
| Total disk allocation | The largest total size of the virtual hard disks. |
| Disk data read, disk data written | The data that the virtual hard disks read and wrote. |
| Average disk operations | The average disk operations each second. Hyper-V counts each 8 KB as one operation. |
| Network data received, network data sent | The total network data. The table below the values shows the data for each remote address range. |

The text below the name shows the time that the values cover. A dash (—) shows a value that the host does not give.

### 2.3 Reset the counters

CAUTION: YOU CANNOT UNDO A RESET.

1. Click Reset Counters.
2. Click Yes.

All the values go to zero. Metering stays on.

### 2.4 Turn off metering

CAUTION: HYPER-V DISCARDS THE COLLECTED VALUES.

1. Click Turn Off.
2. Click Yes.

## 3. Limits

- Network values are only for the remote address ranges that Hyper-V meters. When you turn on metering, Hyper-V meters all IPv4 and IPv6 traffic (0.0.0.0/0 and ::/0).
- The values are averages and totals. For live graphs, see [PERFORMANCE.md](PERFORMANCE.md).
