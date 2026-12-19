using HyperVmware.Cli.Core;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// The base class of all hvrun commands. It checks the number of parameters and the keywords,
/// and gives the help text. A subclass does the work in <see cref="ExecuteAsync"/>.
/// </summary>
public abstract class CliCommand
{
    /// <summary>The command name, for example "start". The comparison ignores case.</summary>
    public abstract string Name { get; }

    /// <summary>The parameters in the help text, for example "VM [hard|soft]".</summary>
    public abstract string Syntax { get; }

    /// <summary>One sentence that tells what the command does.</summary>
    public abstract string Summary { get; }

    /// <summary>The minimum number of parameters.</summary>
    protected virtual int MinParameters => 0;

    /// <summary>The maximum number of parameters.</summary>
    protected virtual int MaxParameters => MinParameters;

    /// <summary>The usage line, for example "hvrun start VM [gui|nogui]".</summary>
    public string Usage => Syntax.Length == 0 ? $"hvrun {Name}" : $"hvrun {Name} {Syntax}";

    /// <summary>
    /// Checks the number of parameters and runs the command.
    /// </summary>
    /// <param name="context">The command context.</param>
    /// <param name="parameters">The parameters that follow the command name.</param>
    /// <returns>A task that completes when the command is done.</returns>
    /// <exception cref="CliException">The parameters are not correct, or the command failed.</exception>
    public Task RunAsync(CliContext context, IReadOnlyList<string> parameters)
    {
        if (parameters.Count < MinParameters || parameters.Count > MaxParameters)
        {
            throw CliException.Usage($"The command {Name} has the wrong number of parameters. Usage: {Usage}");
        }

        return ExecuteAsync(context, parameters);
    }

    /// <summary>
    /// Does the work of the command. The number of parameters is correct.
    /// </summary>
    /// <param name="context">The command context.</param>
    /// <param name="parameters">The parameters that follow the command name.</param>
    /// <returns>A task that completes when the command is done.</returns>
    protected abstract Task ExecuteAsync(CliContext context, IReadOnlyList<string> parameters);

    /// <summary>
    /// Reads an optional keyword parameter, for example "hard" or "soft".
    /// </summary>
    /// <param name="parameters">The parameters.</param>
    /// <param name="index">The position of the keyword.</param>
    /// <param name="allowed">The accepted keywords. The first one is the default when the parameter is not there.</param>
    /// <returns>The keyword in lower case.</returns>
    /// <exception cref="CliException">The parameter is not one of the accepted keywords.</exception>
    protected string Keyword(IReadOnlyList<string> parameters, int index, params string[] allowed)
    {
        if (index >= parameters.Count)
        {
            return allowed[0];
        }

        string value = parameters[index];
        return allowed.FirstOrDefault(a => a.Equals(value, StringComparison.OrdinalIgnoreCase))
            ?? throw CliException.Usage($"The command {Name} does not accept \"{value}\". Usage: {Usage}");
    }
}
