namespace HyperVmware.Services;

/// <summary>
/// The common argument checks and error handling of the host services.
/// </summary>
public static class ServiceGuard
{
    /// <summary>
    /// Checks that a value is a GUID and gives it in upper case.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="what">The name of the object for the error message, for example "virtual machine".</param>
    /// <returns>The GUID in upper case.</returns>
    /// <exception cref="HyperVServiceException">The value is not a GUID.</exception>
    public static string RequireGuid(string? value, string what) =>
        Guid.TryParse(value, out Guid guid)
            ? guid.ToString().ToUpperInvariant()
            : throw new HyperVServiceException($"Select a {what}.");

    /// <summary>
    /// Runs an operation without a result and changes unexpected errors to <see cref="HyperVServiceException"/>.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <param name="what">The operation text for the error message, for example "delete the snapshot".</param>
    /// <returns>A task that completes when the operation is done.</returns>
    public static Task RunAsync(Func<Task> operation, string what) =>
        RunAsync(async () => { await operation(); return true; }, what);

    /// <summary>
    /// Runs an operation and changes unexpected errors to <see cref="HyperVServiceException"/>.
    /// A stop request and a <see cref="HyperVServiceException"/> go to the caller without a change.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="operation">The operation.</param>
    /// <param name="what">The operation text for the error message, for example "delete the snapshot".</param>
    /// <returns>The result of the operation.</returns>
    public static async Task<T> RunAsync<T>(Func<Task<T>> operation, string what)
    {
        try
        {
            return await operation();
        }
        catch (Exception ex) when (ex is not HyperVServiceException and not OperationCanceledException)
        {
            throw new HyperVServiceException($"Cannot {what}: {ex.Message}", ex);
        }
    }
}
