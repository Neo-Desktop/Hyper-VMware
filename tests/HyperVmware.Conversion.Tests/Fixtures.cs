namespace HyperVmware.Conversion.Tests;

/// <summary>
/// The test files in the Fixtures folder.
/// </summary>
internal static partial class Fixtures
{
    /// <summary>
    /// A 16 MiB stream-optimized VMDK from qemu-img (an independent writer). It has 64 KiB of 0xAB at 1 MiB, and the
    /// text "HYPER-VMWARE STREAM-OPTIMIZED FIXTURE" 100 times at 15 MiB. All other bytes are zero.
    /// </summary>
    public static string StreamOptimized => Path.Combine(AppContext.BaseDirectory, "Fixtures", "stream-optimized.vmdk");

    /// <summary>
    /// Gives the expected content of <see cref="StreamOptimized"/>.
    /// </summary>
    /// <returns>The 16 MiB of data.</returns>
    public static byte[] StreamOptimizedContent()
    {
        byte[] data = new byte[16 << 20];
        Array.Fill(data, (byte)0xAB, 1 << 20, 65536);
        byte[] text = System.Text.Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("HYPER-VMWARE STREAM-OPTIMIZED FIXTURE", 100)));
        text.CopyTo(data, 15 << 20);
        return data;
    }
}

/// <summary>
/// The test files in the Fixtures folder: a snapshot chain.
/// </summary>
internal static partial class Fixtures
{
    /// <summary>
    /// The folder of an 8 MiB snapshot chain from qemu-img: "base.vmdk" and the child "base-000001.vmdk".
    /// The parent has bytes 0 to 255 (32 times) at 0 and 4 KiB of 0x02 at 4 MiB. The child has 512 bytes of 0x4D at 4096.
    /// </summary>
    public static string SnapshotFolder => Path.Combine(AppContext.BaseDirectory, "Fixtures", "snapshot");

    /// <summary>
    /// Gives the current state of the snapshot chain.
    /// </summary>
    /// <returns>The 8 MiB of data.</returns>
    public static byte[] SnapshotContent()
    {
        byte[] data = new byte[8 << 20];
        for (int i = 0; i < 8192; i++)
        {
            data[i] = (byte)i;
        }

        Array.Fill(data, (byte)0x02, 4 << 20, 4096);
        Array.Fill(data, (byte)0x4D, 4096, 512);
        return data;
    }
}

/// <summary>
/// A progress that calls its action on the thread of the report, so that the tests see each value at once.
/// </summary>
/// <typeparam name="T">The value type.</typeparam>
/// <param name="action">The action.</param>
internal sealed class SyncProgress<T>(Action<T> action) : IProgress<T>
{
    /// <inheritdoc />
    public void Report(T value) => action(value);
}
