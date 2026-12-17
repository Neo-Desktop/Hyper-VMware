namespace HyperVmware.Displays;

/// <summary>
/// One monitor of the computer that shows the console.
/// </summary>
/// <param name="Id">
/// The monitor ID. It is the position of the monitor in the order of the Windows function
/// EnumDisplayMonitors, from 0. The Remote Desktop property "SelectedMonitors" uses these numbers.
/// They are the same numbers that "mstsc /l" shows on a typical computer.
/// </param>
/// <param name="DeviceName">The device name, for example "\\.\DISPLAY1".</param>
/// <param name="Bounds">The position and the size of the monitor on the desktop, in physical pixels.</param>
/// <param name="IsPrimary">True for the primary monitor.</param>
public sealed record HostMonitor(int Id, string DeviceName, DisplayRect Bounds, bool IsPrimary);
