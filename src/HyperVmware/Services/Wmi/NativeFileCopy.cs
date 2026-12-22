using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace HyperVmware.Services.Wmi;

/// <summary>
/// Copies a large file with CopyFileEx. Windows can then use block cloning or an offloaded copy,
/// and the caller gets the progress and can stop the copy.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class NativeFileCopy
{
    private const uint FailIfExists = 0x1;
    private const int RequestAborted = 1235;
    private const uint ProgressContinue = 0;
    private const uint ProgressCancel = 1;

    private delegate uint ProgressRoutine(
        long totalSize, long transferred, long streamSize, long streamTransferred, uint stream, uint reason, IntPtr source, IntPtr target, IntPtr data);

    /// <summary>
    /// Copies a file. The target must not exist. When the copy stops, Windows removes the part of the target.
    /// </summary>
    /// <param name="source">The source file.</param>
    /// <param name="target">The new file.</param>
    /// <param name="percent">Gets the percent complete.</param>
    /// <param name="cancellationToken">Token to stop the copy.</param>
    /// <exception cref="IOException">The copy failed.</exception>
    /// <exception cref="OperationCanceledException">The copy was stopped.</exception>
    public static void Copy(string source, string target, Action<int> percent, CancellationToken cancellationToken)
    {
        uint OnProgress(long total, long transferred, long a, long b, uint c, uint d, IntPtr e, IntPtr f, IntPtr g)
        {
            percent(total > 0 ? (int)(transferred * 100 / total) : 100);
            return cancellationToken.IsCancellationRequested ? ProgressCancel : ProgressContinue;
        }

        cancellationToken.ThrowIfCancellationRequested();
        ProgressRoutine routine = OnProgress;
        bool copied = CopyFileEx(source, target, routine, IntPtr.Zero, IntPtr.Zero, FailIfExists);
        int error = copied ? 0 : Marshal.GetLastWin32Error();
        GC.KeepAlive(routine);

        if (error == RequestAborted)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        if (error != 0)
        {
            throw new IOException($"Cannot copy {source} to {target}: {new Win32Exception(error).Message}");
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "CopyFileExW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CopyFileEx(
        string source, string target, ProgressRoutine progress, IntPtr data, IntPtr cancel, uint flags);
}
