using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using HyperVmware.Displays;

namespace HyperVmware.Services;

/// <summary>
/// Reads the monitors of this computer with the Windows functions EnumDisplayMonitors and GetMonitorInfo.
/// The values are physical pixels, because the application is per-monitor DPI aware.
/// </summary>
[SupportedOSPlatform("windows")]
public static class HostMonitors
{
    private const uint MonitorInfoPrimary = 1;

    /// <summary>
    /// The callback of EnumDisplayMonitors.
    /// </summary>
    /// <param name="monitor">The monitor handle.</param>
    /// <param name="hdc">Not used.</param>
    /// <param name="rect">Not used.</param>
    /// <param name="data">Not used.</param>
    /// <returns>True to continue.</returns>
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate bool MonitorEnumProc(nint monitor, nint hdc, nint rect, nint data);

    /// <summary>
    /// Gives the monitors of this computer. The ID of each monitor is its position in the order of EnumDisplayMonitors.
    /// </summary>
    /// <returns>The monitors. The list is empty when Windows gives no monitor.</returns>
    public static IReadOnlyList<HostMonitor> GetAll()
    {
        var handles = new List<nint>(4);
        MonitorEnumProc callback = (monitor, _, _, _) =>
        {
            handles.Add(monitor);
            return true;
        };

        EnumDisplayMonitors(0, 0, callback, 0);
        GC.KeepAlive(callback);

        var result = new List<HostMonitor>(handles.Count);
        foreach (nint handle in handles)
        {
            if (TryRead(handle, out MonitorInfoEx info))
            {
                result.Add(new HostMonitor(
                    result.Count,
                    info.DeviceName,
                    DisplayRect.FromEdges(info.Monitor.Left, info.Monitor.Top, info.Monitor.Right, info.Monitor.Bottom),
                    (info.Flags & MonitorInfoPrimary) != 0));
            }
        }

        return result;
    }

    /// <summary>
    /// Reads the data of one monitor.
    /// </summary>
    /// <param name="handle">The monitor handle.</param>
    /// <param name="info">The data.</param>
    /// <returns>True when Windows gives the data.</returns>
    private static bool TryRead(nint handle, out MonitorInfoEx info)
    {
        info = new MonitorInfoEx { Size = (uint)Marshal.SizeOf<MonitorInfoEx>(), DeviceName = string.Empty };
        return GetMonitorInfoW(handle, ref info);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(nint hdc, nint clip, MonitorEnumProc callback, nint data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfoEx info);

    /// <summary>The Win32 RECT structure.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    /// <summary>The Win32 MONITORINFOEXW structure.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public uint Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
    }
}
