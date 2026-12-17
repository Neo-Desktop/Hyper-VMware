using HyperVmware.Models;

namespace HyperVmware.Services;

/// <summary>
/// Gives sample virtual machines. Use this service to run the UI on a computer
/// that does not have Hyper-V. Start the application with --demo to use it.
/// </summary>
public sealed class DemoHyperVService : IHyperVService
{
    /// <summary>The virtual machines that the New Virtual Machine wizard made in demo mode, by GUID.</summary>
    private static readonly Dictionary<string, VirtualMachine> Added = new(StringComparer.OrdinalIgnoreCase);

    private readonly DateTime _started = DateTime.UtcNow;

    /// <summary>
    /// Adds a virtual machine to the demo list, or replaces it when it is already in the list.
    /// </summary>
    /// <param name="machine">The virtual machine.</param>
    public static void AddMachine(VirtualMachine machine)
    {
        lock (Added)
        {
            Added[machine.Id] = machine;
        }
    }

    /// <summary>
    /// Removes a virtual machine that <see cref="AddMachine"/> added.
    /// </summary>
    /// <param name="id">The GUID.</param>
    public static void RemoveMachine(string id)
    {
        lock (Added)
        {
            Added.Remove(id);
        }
    }

    /// <inheritdoc />
    public string HostDisplayName => "demo-host";

    /// <inheritdoc />
    public Task ConnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<IReadOnlyList<VirtualMachine>> GetVirtualMachinesAsync(CancellationToken cancellationToken = default)
    {
        TimeSpan elapsed = DateTime.UtcNow - _started;

        IReadOnlyList<VirtualMachine> list = new[]
        {
            Sample("Domain Controller", VmState.Running, TimeSpan.FromDays(12) + elapsed, 2, 4096, false, 2, "Windows Server 2022 domain controller.") with { Protection = VmProtection.Shielded },
            Sample("Ubuntu 24.04 Dev", VmState.Running, TimeSpan.FromHours(3) + elapsed, 4, 8192, true, 2, "Build box."),
            Sample("Windows 11 Test", VmState.Off, TimeSpan.Zero, 4, 8192, true, 2, string.Empty) with { Protection = VmProtection.Encrypted },
            Sample("Legacy XP", VmState.Saved, TimeSpan.Zero, 1, 512, false, 1, "Old line-of-business app."),
            Sample("pfSense Router", VmState.Paused, TimeSpan.Zero, 2, 2048, false, 1, string.Empty),
        };

        lock (Added)
        {
            if (Added.Count > 0)
            {
                list = list.Concat(Added.Values)
                    .OrderBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
            }
        }

        return Task.FromResult(list);
    }

    /// <inheritdoc />
    /// <remarks>The demo service draws a simple desktop: a colored background, two windows and a taskbar.</remarks>
    public Task<VmThumbnail?> GetThumbnailAsync(string vmId, int width, int height, CancellationToken cancellationToken = default)
    {
        // The background color comes from the identifier, so each virtual machine has a different desktop.
        int seed = vmId.GetHashCode(StringComparison.Ordinal);
        ushort background = Rgb565((byte)(0x10 + (seed & 0x3F)), (byte)(0x40 + ((seed >> 6) & 0x3F)), (byte)(0x90 + ((seed >> 12) & 0x3F)));
        ushort window = Rgb565(0xF3, 0xF3, 0xF3);
        ushort title = Rgb565(0x00, 0x79, 0xB8);
        ushort taskbar = Rgb565(0x20, 0x20, 0x20);

        byte[] data = new byte[width * height * 2];
        int taskbarTop = height - Math.Max(8, height / 16);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                ushort color = background;
                if (y >= taskbarTop)
                {
                    color = taskbar;
                }
                else if (InRect(x, y, width / 10, height / 8, width / 2, height / 2))
                {
                    color = y < height / 8 + height / 24 ? title : window;
                }
                else if (InRect(x, y, width * 5 / 12, height * 3 / 8, width / 2, height * 2 / 5))
                {
                    color = y < height * 3 / 8 + height / 24 ? title : window;
                }

                int i = (y * width + x) * 2;
                data[i] = (byte)color;
                data[i + 1] = (byte)(color >> 8);
            }
        }

        return Task.FromResult<VmThumbnail?>(new VmThumbnail(width, height, data));
    }

    /// <summary>
    /// Gives true when a point is in a rectangle.
    /// </summary>
    /// <param name="x">The point X.</param>
    /// <param name="y">The point Y.</param>
    /// <param name="left">The rectangle left edge.</param>
    /// <param name="top">The rectangle top edge.</param>
    /// <param name="w">The rectangle width.</param>
    /// <param name="h">The rectangle height.</param>
    /// <returns>True when the point is in the rectangle.</returns>
    private static bool InRect(int x, int y, int left, int top, int w, int h)
        => x >= left && x < left + w && y >= top && y < top + h;

    /// <summary>
    /// Packs an 8-bit RGB color into RGB 565.
    /// </summary>
    /// <param name="r">Red.</param>
    /// <param name="g">Green.</param>
    /// <param name="b">Blue.</param>
    /// <returns>The packed color.</returns>
    private static ushort Rgb565(byte r, byte g, byte b) => (ushort)(((r >> 3) << 11) | ((g >> 2) << 5) | (b >> 3));

    /// <summary>
    /// Makes one sample virtual machine. The identifier comes from the name, so it stays the same while the application runs.
    /// </summary>
    /// <param name="name">The display name.</param>
    /// <param name="state">The power state.</param>
    /// <param name="uptime">The time since start.</param>
    /// <param name="cpus">The number of virtual processors.</param>
    /// <param name="memoryMB">The memory in megabytes.</param>
    /// <param name="dynamic">True when dynamic memory is on.</param>
    /// <param name="generation">The generation (1 or 2).</param>
    /// <param name="notes">The notes text.</param>
    /// <returns>The sample virtual machine.</returns>
    private static VirtualMachine Sample(
        string name, VmState state, TimeSpan uptime, int cpus, long memoryMB, bool dynamic, int generation, string notes)
    {
        byte[] bytes = new byte[16];
        BitConverter.GetBytes(name.GetHashCode(StringComparison.Ordinal)).CopyTo(bytes, 0);
        bytes[15] = (byte)name.Length;

        return new VirtualMachine
        {
            Id = new Guid(bytes).ToString().ToUpperInvariant(),
            Name = name,
            State = state,
            Uptime = uptime,
            ProcessorCount = cpus,
            MemoryMB = memoryMB,
            DynamicMemory = dynamic,
            Generation = generation,
            ConfigurationVersion = "11.0",
            Notes = notes,
            Health = "OK",
        };
    }
}
