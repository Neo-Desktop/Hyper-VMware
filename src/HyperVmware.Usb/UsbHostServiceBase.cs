namespace HyperVmware.Usb;

/// <summary>
/// The shared part of the USB host services. It checks the arguments, sorts the device list and changes
/// errors to <see cref="UsbPassthroughException"/>. Subclasses do only the server-specific operations.
/// </summary>
public abstract class UsbHostServiceBase : IUsbHostService
{
    /// <inheritdoc />
    public abstract Task<UsbHostStatus> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public async Task<IReadOnlyList<UsbDevice>> GetDevicesAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<UsbDevice> devices = await ReadDevicesAsync(cancellationToken).ConfigureAwait(false);
        var sorted = devices.ToArray();
        Array.Sort(sorted, CompareDevices);
        return sorted;
    }

    /// <inheritdoc />
    public Task ShareAsync(string busId, bool force, CancellationToken cancellationToken = default)
    {
        UsbBusId.Validate(busId);
        return RunAsync("share", busId, ct => ShareCoreAsync(busId, force, ct), cancellationToken);
    }

    /// <inheritdoc />
    public Task UnshareAsync(string busId, CancellationToken cancellationToken = default)
    {
        UsbBusId.Validate(busId);
        return RunAsync("stop sharing", busId, ct => UnshareCoreAsync(busId, ct), cancellationToken);
    }

    /// <inheritdoc />
    public Task DetachAsync(string busId, CancellationToken cancellationToken = default)
    {
        UsbBusId.Validate(busId);
        return RunAsync("disconnect", busId, ct => DetachCoreAsync(busId, ct), cancellationToken);
    }

    /// <summary>Reads the devices in any order.</summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The devices.</returns>
    protected abstract Task<IReadOnlyList<UsbDevice>> ReadDevicesAsync(CancellationToken cancellationToken);

    /// <summary>Shares a device. The bus ID is valid.</summary>
    /// <param name="busId">The bus ID.</param>
    /// <param name="force">True to replace the host driver at once.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes at the end of the operation.</returns>
    protected abstract Task ShareCoreAsync(string busId, bool force, CancellationToken cancellationToken);

    /// <summary>Stops the share of a device. The bus ID is valid.</summary>
    /// <param name="busId">The bus ID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes at the end of the operation.</returns>
    protected abstract Task UnshareCoreAsync(string busId, CancellationToken cancellationToken);

    /// <summary>Disconnects the client of a device. The bus ID is valid.</summary>
    /// <param name="busId">The bus ID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes at the end of the operation.</returns>
    protected abstract Task DetachCoreAsync(string busId, CancellationToken cancellationToken);

    /// <summary>
    /// Compares two devices for the list order: plugged-in devices by bus number and port number, then the others by description.
    /// </summary>
    /// <param name="a">The first device.</param>
    /// <param name="b">The second device.</param>
    /// <returns>A negative number, zero or a positive number, as <see cref="IComparer{T}.Compare"/>.</returns>
    internal static int CompareDevices(UsbDevice a, UsbDevice b)
    {
        if (a.BusId is null || b.BusId is null)
        {
            int byPresence = (a.BusId is null).CompareTo(b.BusId is null);
            return byPresence != 0 ? byPresence : string.Compare(a.Description, b.Description, StringComparison.CurrentCultureIgnoreCase);
        }

        return SortKey(a.BusId).CompareTo(SortKey(b.BusId));
    }

    /// <summary>
    /// Gives a number that sorts bus IDs by bus, then by port. "2-10" comes after "2-9".
    /// </summary>
    /// <param name="busId">A valid bus ID.</param>
    /// <returns>The sort key.</returns>
    private static int SortKey(string busId)
    {
        int dash = busId.IndexOf('-');
        return (int.Parse(busId.AsSpan(0, dash)) << 8) | int.Parse(busId.AsSpan(dash + 1));
    }

    /// <summary>
    /// Runs one operation and changes unexpected errors to <see cref="UsbPassthroughException"/>.
    /// </summary>
    /// <param name="verb">The operation name for the error text, for example "share".</param>
    /// <param name="busId">The bus ID for the error text.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes at the end of the operation.</returns>
    private static async Task RunAsync(string verb, string busId, Func<CancellationToken, Task> operation, CancellationToken cancellationToken)
    {
        try
        {
            await operation(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not UsbPassthroughException and not OperationCanceledException)
        {
            throw new UsbPassthroughException($"Cannot {verb} the USB device {busId}: {ex.Message}", ex);
        }
    }
}
