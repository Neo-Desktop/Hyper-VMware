# VNC access to a virtual machine console

This document gives the procedure, the limits and the design of the VNC server. For the overview, see [USER-GUIDE.md](USER-GUIDE.md#416-connect-to-a-console-with-vnc) and [ARCHITECTURE.md](ARCHITECTURE.md#43-vnc-server).

## 1. Procedure

Hyper-VMware has a VNC server for each virtual machine, as the VMware "Remote Display" setting. Any VNC client (for example TigerVNC, RealVNC or TightVNC) can show the console and send the keyboard and the mouse.

1. Select the virtual machine.
2. Click VM > Remote Console Access.
3. Under VNC, select "Enable VNC access to this virtual machine".
4. Type the port. The first port is 5900. Each virtual machine needs a different port.
5. Type a password. VNC uses the first 8 characters only.
6. To use an SSH tunnel only, select "Listen on this computer only".
7. Click Apply. The status shows the port and the number of connected clients.

On the other computer, connect the VNC client to `<host>:<port>`.

## 2. Limits

- The VNC server runs in Hyper-VMware. It stops when you close Hyper-VMware, and it starts again when you open Hyper-VMware and connect to the same host.
- The display updates about 6 times each second. It is slower than the live console.
- The clipboard is not available through VNC.
- VNC passwords are weak. Use VNC on a trusted network only, or through a VPN or an SSH tunnel.
- The Windows firewall must let the port through.

## 3. Design

| Class | Function |
|---|---|
| `VncManager` | Starts the saved VNC servers when a host connects, and applies new settings from the Remote Console Access dialog. |
| `VncSettingsStore` | Keeps the settings in `%LOCALAPPDATA%\HyperVmware\vnc.json`. The passwords are encrypted with DPAPI for the current user. |
| `VncServer` | Listens on one TCP port for one virtual machine. It runs one `RfbClientSession` for each client. |
| `VmFrameSource` | Reads the display with `GetVirtualSystemThumbnailImage` at the real resolution (from `Msvm_VideoHead`), at most each 150 ms, only while clients are connected. It changes RGB 565 to 32-bit pixels with a 65536-entry lookup table. It publishes a frame only when the pixels change. All clients share the frames. |
| `RfbClientSession` | RFB 3.3, 3.7 and 3.8 (RFC 6143). Security: VNC authentication (`VncAuth`, DES), or none when the server listens on the loopback address only and has no password. Encodings: Raw and Zlib (one zlib stream for each session), and the DesktopSize pseudo-encoding. An incremental request waits for a new frame, and the session sends only the 64 × 64 tiles that changed. Tiles that touch in a row become one rectangle. |
| `IVmInputService` / `WmiVmInputService` | Sends input through `Msvm_Keyboard.PressKey` and `ReleaseKey` (virtual-key codes), and `Msvm_SyntheticMouse` (or `Msvm_Ps2Mouse`) `SetAbsolutePosition`, `SetButtonState` and `SetScrollPosition`. It keeps the device objects of each virtual machine. Input calls run one at a time, in order. |
| `KeysymMap` | Changes X11 keysyms to virtual-key codes. Characters that are not letters or digits use the keyboard layout of the host (`VkKeyScanW`). |

Each session queues the input events. When a pointer move follows another move with the same buttons, the session drops the first move. Thus, a slow host does not fall behind the client.

`WmiHyperVService.GetThumbnailAsync` keeps the management service object and the settings path of each virtual machine, so that each frame needs one WMI call.
