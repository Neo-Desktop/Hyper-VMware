using HyperVmware.Usb;

namespace HyperVmware.Usb.Tests;

/// <summary>
/// A process runner that records each call and gives prepared results.
/// </summary>
internal sealed class FakeProcessRunner : IProcessRunner
{
    private readonly Func<IReadOnlyList<string>, ProcessResult> _respond;

    /// <summary>
    /// Makes the fake runner.
    /// </summary>
    /// <param name="respond">Gives the result for the arguments of a call.</param>
    public FakeProcessRunner(Func<IReadOnlyList<string>, ProcessResult> respond)
    {
        _respond = respond;
    }

    /// <summary>The calls, in order.</summary>
    public List<(string File, IReadOnlyList<string> Arguments, string? Input, bool Elevate)> Calls { get; } = new();

    /// <inheritdoc />
    public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, string? standardInput = null, bool elevate = false, CancellationToken cancellationToken = default)
    {
        Calls.Add((fileName, arguments, standardInput, elevate));
        return Task.FromResult(_respond(arguments));
    }

    /// <summary>
    /// Gives a successful result with an output text.
    /// </summary>
    /// <param name="output">The output text.</param>
    /// <returns>The result.</returns>
    public static ProcessResult Ok(string output = "") => new(0, output, string.Empty);
}
