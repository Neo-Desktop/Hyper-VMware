using HyperVmware.Displays;

namespace HyperVmware.Display.Tests;

/// <summary>
/// Sample monitor arrangements for the tests.
/// </summary>
internal static class TestMonitors
{
    /// <summary>
    /// Three monitors in a row: 0 (left, 1920 x 1080), 1 (center, primary, 2560 x 1440), 2 (right, 1920 x 1080).
    /// The IDs are not in position order, as on a real computer.
    /// </summary>
    public static IReadOnlyList<HostMonitor> Row { get; } =
    [
        new(0, @"\\.\DISPLAY2", new DisplayRect(-1920, 0, 1920, 1080), false),
        new(1, @"\\.\DISPLAY1", new DisplayRect(0, 0, 2560, 1440), true),
        new(2, @"\\.\DISPLAY3", new DisplayRect(2560, 0, 1920, 1080), false),
    ];

    /// <summary>Two monitors with a gap of 100 pixels between them. Monitor 0 is primary.</summary>
    public static IReadOnlyList<HostMonitor> WithGap { get; } =
    [
        new(0, @"\\.\DISPLAY1", new DisplayRect(0, 0, 1920, 1080), true),
        new(1, @"\\.\DISPLAY2", new DisplayRect(2020, 0, 1920, 1080), false),
    ];

    /// <summary>One monitor.</summary>
    public static IReadOnlyList<HostMonitor> One { get; } =
    [
        new(0, @"\\.\DISPLAY1", new DisplayRect(0, 0, 1920, 1080), true),
    ];
}
