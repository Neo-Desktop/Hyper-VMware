# Templates

This document gives the procedures for template mode, and the design of the function. Template mode is the same as "Enable Template mode (to be used for cloning)" in VMware Workstation.

## 1. What a template is

A template is a virtual machine that is the parent of linked clones. The disks of a linked clone use the snapshot disks of the template as parents. If these disks change, move or go away, the linked clones do not start. Template mode stops the operations in Hyper-VMware that do this.

| Operation | With template mode on |
|---|---|
| Delete from Disk | Not available. |
| Delete a snapshot, or a snapshot and its children | Not available. The Snapshot Manager tells why. |
| Migrate (to a different host or a different folder) | Stopped with a message. |
| Virtual Disk Utilities (compact, convert, mount) | Stopped with a message. |
| Start, settings, rename, take snapshots, go to a snapshot | Available. These operations do not change the disks of existing snapshots. |
| Clone and export | Available. Clone from a snapshot is the usual use of a template. |

The library tree shows "(template)" after the name of a template. The summary page shows "Template mode".

> **CAUTION:** Template mode is stored in the library of this computer (see [LIBRARY.md](LIBRARY.md)). Hyper-V does not know it. Hyper-V Manager, PowerShell and Hyper-VMware on a different computer can still delete the template or its snapshots.

## 2. Procedures

### 2.1 Make a template

1. Install the guest operating system and the applications in the virtual machine.
2. Shut down the virtual machine.
3. Take a snapshot, for example "Base image". See [SNAPSHOTS.md](SNAPSHOTS.md).
4. Right-click the virtual machine and click Manage > Template Mode. You can also click VM > Manage > Template Mode.
5. Read the message, then click Yes.

### 2.2 Make a linked clone of a template

1. Push Ctrl+M to open the Snapshot Manager of the template.
2. Select the snapshot.
3. Click Clone. The Clone wizard opens with the snapshot selected.
4. Select "Create a linked clone", type the name, and click Finish.

For the wizard, see [CLONE.md](CLONE.md).

### 2.3 Turn off template mode

1. Right-click the virtual machine and click Manage > Template Mode.
2. Read the message, then click Yes.

Before you delete a snapshot of a former template, make sure that no linked clone uses it.

## 3. Design

| Class | Function |
|---|---|
| `Library/LibraryEntry.IsTemplate` | The stored value, in the library file of the host. Older files have no value, which gives "off". |
| `Library/VmLibrary` | `IsTemplate` and `SetTemplate`. `TransferEntry` keeps the value when a virtual machine moves to a different host. |
| `Manage/VmTemplateRules` | The pure rules: the operations that template mode blocks (`TemplateGuardedOperation`), the reason text and the confirmation text. It has no WPF or WMI code. |
| `ViewModels/VmItemViewModel` | `IsTemplate` and `TemplateText` for the library tree and the summary page. |
| `ViewModels/Snapshots/SnapshotManagerViewModel` | `IsTemplate` disables the delete commands and shows `TemplateNotice`. |
| `MainWindow.Templates.cs` | The Template Mode command, and `IsBlockedByTemplate`, which the delete, migrate and disk commands call. |

Tests: `tests/HyperVmware.Manage.Tests/VmTemplateRulesTests.cs`, the template tests in `tests/HyperVmware.Library.Tests`, and `Template_CannotDeleteSnapshots` in `tests/HyperVmware.Tests/Snapshots`.
