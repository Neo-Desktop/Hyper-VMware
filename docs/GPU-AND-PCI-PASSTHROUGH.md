# GPU Partitions and PCI Devices

This document is written in ASD-STE100 Simplified Technical English.

The settings dialog can give a virtual machine a part of a host GPU (GPU partitioning, GPU-P) or all of a host PCI Express device (Discrete Device Assignment, DDA). VMware Workstation calls the second function "PCI passthrough". For the other settings, see [VM-SETTINGS.md](VM-SETTINGS.md).

## 1. Compare the two functions

| Function | Item in Add... | What the virtual machine gets | Host |
|---|---|---|---|
| GPU partitioning | GPU Partition (GPU-P) | A part of a GPU. Many virtual machines can use the same GPU. | A GPU and a driver that support partitioning. Microsoft supports GPU-P on Windows Server 2025 and later. Windows 11 can also have partitionable GPUs. |
| Discrete Device Assignment | PCI Device (Discrete Device Assignment) | All of one PCI Express device, for example a GPU or an NVMe disk. The host cannot use the device. | Windows Server with DDA. The device must be dismounted from the host. |

A GPU can be a partitionable GPU or an assigned device. It cannot be both.

## 2. Settings that the dialog changes

Hyper-V needs these settings for the two functions. When the virtual machine has one or more of these devices, the dialog sets them when you click OK or Apply:

| Setting | Value | Where to see it |
|---|---|---|
| When the host shuts down | Turn off the virtual machine | Options > Start/Stop |
| Guest-controlled cache types | On | The "Requirements" box of the device page |
| Memory-mapped I/O (MMIO) space below 4 GB | 3072 MB or more | The "Requirements" box of the device page |
| Memory-mapped I/O (MMIO) space above 4 GB | 33280 MB or more | The "Requirements" box of the device page |

The dialog does not make a larger MMIO value smaller. If the guest operating system shows a resource error for the device, increase the MMIO space on the host, for example: `Set-VM -VMName <name> -HighMemoryMappedIoSpace 64GB`.

When you remove all the devices, the dialog does not change these settings back.

## 3. Add a GPU partition

1. Shut down the virtual machine.
2. Open the settings (VM > Settings or Ctrl+D).
3. Click Add... > GPU Partition (GPU-P).
4. In the GPU list, select a GPU, or select "Any GPU (Hyper-V selects)".
5. Optional: select "Set the partition resources" and type the minimum, optimal and maximum values. Click "Use GPU defaults" to start from the values of the GPU. The values use the units of the GPU driver.
6. Click OK or Apply.
7. Start the virtual machine and install the GPU driver in the guest operating system.

The item is not available when the host has no partitionable GPU, or when the virtual machine is not off.

## 4. Assign a PCI device

### 4.1 Prepare the host

Do these steps on the host, in an elevated PowerShell window:

1. Find the location path of the device, for example: `(Get-PnpDeviceProperty -InstanceId '<instance id>' DEVPKEY_Device_LocationPaths).Data[0]`.
2. Disable the device: `Disable-PnpDevice -InstanceId '<instance id>'`.
3. Dismount the device from the host: `Dismount-VMHostAssignableDevice -LocationPath '<location path>'`. If the device has no mitigation driver from its vendor, add `-Force`.

### 4.2 Add the device

1. Shut down the virtual machine.
2. Open the settings (VM > Settings or Ctrl+D).
3. Click Add... > PCI Device (Discrete Device Assignment).
4. In the device list, select the device. The list shows only the devices that are dismounted and that no other virtual machine uses.
5. Click OK or Apply.

You cannot change the device of an assignment that exists. Remove the PCI device and add a new one.

### 4.3 Give the device back to the host

1. Shut down the virtual machine.
2. Select the PCI device and click Remove. Click OK or Apply. The device stays dismounted, so that you can assign it to a different virtual machine.
3. To use the device on the host again, run on the host: `Mount-VMHostAssignableDevice -LocationPath '<location path>'`. Then enable the device in Device Manager.

## 5. Troubleshooting

| Message or symptom | Cause | Remedy |
|---|---|---|
| The Add... items are not available. | The virtual machine is not off, or the host has no partitionable GPU or dismounted device. | Shut down the virtual machine. Prepare the host (see 4.1). Close and open the dialog again. |
| "Assign the PCI device ... failed" | The device is not dismounted, or a different virtual machine uses it. | Do the steps in 4.1. Remove the device from the other virtual machine. |
| "Add the GPU partition adapter failed" | The host or the GPU does not support partitioning, or all partitions are used. | On the host, run `Get-VMHostPartitionableGpu` and examine the partition count. |
| The virtual machine does not start after you add a device. | The MMIO space is too small for the device. | Increase the MMIO space (see 2). |
| The guest operating system does not show the GPU. | The guest has no GPU driver. | Install the driver of the GPU vendor in the guest. |

## 6. References

* Microsoft: [GPU partitioning](https://learn.microsoft.com/windows-server/virtualization/hyper-v/gpu-partitioning)
* Microsoft: [Deploy graphics devices by using Discrete Device Assignment](https://learn.microsoft.com/windows-server/virtualization/hyper-v/deploy/deploying-graphics-devices-using-dda)
* WMI classes: [Msvm_GpuPartitionSettingData](https://learn.microsoft.com/windows/win32/hyperv_v2/msvm-gpupartitionsettingdata), [Msvm_PartitionableGpu](https://learn.microsoft.com/windows/win32/hyperv_v2/msvm-partitionablegpu), [Msvm_PciExpressSettingData](https://learn.microsoft.com/windows/win32/hyperv_v2/msvm-pciexpresssettingdata), [Msvm_PciExpress](https://learn.microsoft.com/windows/win32/hyperv_v2/msvm-pciexpress)
