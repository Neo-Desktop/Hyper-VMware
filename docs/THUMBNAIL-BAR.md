# Thumbnail Bar

The thumbnail bar is at the bottom of the main window, above the status bar. It shows a small live picture of each powered-on virtual machine of all connected hosts, as the thumbnail bar of VMware Workstation does.

![The thumbnail bar below the Home tab](images/home.png)

## 1. Procedures

### 1.1 Switch to a running virtual machine

Click its picture in the thumbnail bar. Its tab opens. The picture of the open tab has the selection color. You can also use the arrow keys when the bar has the focus.

### 1.2 Use the commands of a virtual machine

Right-click its picture. The context menu is the same as in the library.

### 1.3 Show or hide the thumbnail bar

Click View > Thumbnail Bar. The bar shows only when at least one virtual machine is on.

## 2. Contents

- The bar shows the virtual machines that are running or paused, and the virtual machines that change from or to these states (for example starting or saving). It does not show the virtual machines that are off or suspended.
- The order is the order of the Home list.
- A colored dot shows the power state, with the colors of the library. Point to a picture to see the state.
- A shielded virtual machine does not give a picture. Its picture shows the virtual machine icon.

## 3. Design

| Part | File | Function |
|---|---|---|
| Schedule | `Library/ThumbnailSchedule.cs` | Tells which virtual machines get a new picture. It does not use WPF. |
| View model | `ViewModels/ThumbnailBarViewModel.cs` | The items, the mark of the open tab, and the refresh. `MainViewModel` updates the items after each refresh of the hosts. |
| Window | `MainWindow.ThumbnailBar.cs` | A timer that refreshes the pictures each 2 seconds, and the request to the host. |

### 3.1 Load on the hosts

Each picture is one request to the host (`GetThumbnailAsync`, 192 x 144 pixels). To keep the load low:

- A running virtual machine gets a new picture after 4 seconds at the earliest.
- Each refresh asks for 4 pictures at most: first the virtual machines without a picture, then the oldest pictures. With many running virtual machines, each picture updates in turn.
- A paused virtual machine gets one picture only, because its screen does not change.
- The timer does nothing when the bar does not show or the window is minimized.

### 3.2 Performance

`tools/LibraryBenchmark` measures one refresh plan for 1260 running virtual machines (Release build, .NET 8, cloud VM):

| Method | Mean time |
|---|---|
| Sort all due virtual machines, then take 4 | 0.63 ms |
| Keep the 4 oldest in a small sorted list during one pass (used) | 0.17 ms |

### 3.3 Tests

- `tests/HyperVmware.Library.Tests/ThumbnailScheduleTests.cs`: the order, the interval, the rotation and the states of the bar.
- `tests/HyperVmware.Tests/ThumbnailBarTests.cs`: the items, the mark of the open tab and the requests of a refresh.
