using System.Text.Json.Serialization;

namespace HyperVmware.Sharing.Protocol;

/// <summary>
/// The operations of the guest agent protocol. The guest sends one request line for each operation.
/// </summary>
public static class AgentOps
{
    /// <summary>The first request of each connection. It tells the host about the guest.</summary>
    public const string Hello = "hello";

    /// <summary>Asks for the shared folders and the credentials to mount them.</summary>
    public const string Shares = "shares";

    /// <summary>Sends one file to the host. The file data follows the "ready" response.</summary>
    public const string Put = "put";

    /// <summary>Does nothing. The guest uses it to keep the connection open.</summary>
    public const string Ping = "ping";
}

/// <summary>
/// One request from the guest agent. The request is one line of JSON. Each operation uses only some of the properties.
/// </summary>
public sealed record AgentRequest
{
    /// <summary>The operation, one of <see cref="AgentOps"/>.</summary>
    public string Op { get; init; } = string.Empty;

    /// <summary>hello: the protocol version of the agent.</summary>
    public int? Version { get; init; }

    /// <summary>hello: "windows" or "linux".</summary>
    public string? Os { get; init; }

    /// <summary>hello: the name and version of the guest operating system, for display.</summary>
    public string? OsName { get; init; }

    /// <summary>hello: the guest user that runs the agent.</summary>
    public string? User { get; init; }

    /// <summary>hello: the guest folder for the files that the user drops on the console, for example the desktop of the user.</summary>
    public string? DropFolder { get; init; }

    /// <summary>hello: the version of the agent, for display.</summary>
    public string? AgentVersion { get; init; }

    /// <summary>put: the relative path of the file, with '/' between the folders.</summary>
    public string? Path { get; init; }

    /// <summary>put: the size of the file in bytes.</summary>
    public long? Size { get; init; }
}

/// <summary>
/// One response from the host. The response is one line of JSON.
/// </summary>
public sealed record AgentResponse
{
    /// <summary>True when the operation succeeded.</summary>
    public bool Ok { get; init; }

    /// <summary>The error text when <see cref="Ok"/> is false.</summary>
    public string? Error { get; init; }

    /// <summary>hello: the protocol version of the host.</summary>
    public int? Version { get; init; }

    /// <summary>hello: the virtual machine name on the host.</summary>
    public string? VmName { get; init; }

    /// <summary>hello: true when the host lets the guest send files.</summary>
    public bool? GuestToHost { get; init; }

    /// <summary>put: true when the host is ready for the file data.</summary>
    public bool? Ready { get; init; }

    /// <summary>put: the path of the received file on the host.</summary>
    public string? SavedPath { get; init; }

    /// <summary>shares: the folders and the credentials.</summary>
    public ShareGrant? Shares { get; init; }

    /// <summary>A response for a failed operation.</summary>
    /// <param name="error">The error text.</param>
    /// <returns>The response.</returns>
    public static AgentResponse Fail(string error) => new() { Error = error };
}

/// <summary>
/// The data that a guest needs to mount its shared folders over SMB.
/// </summary>
/// <param name="Domain">The host computer name. The guest signs in as Domain\Account.</param>
/// <param name="Account">The local account of the virtual machine on the host.</param>
/// <param name="Password">The password of the account. Empty when <paramref name="Folders"/> is empty.</param>
/// <param name="Hosts">The host addresses to try, in order: IP addresses first, then names.</param>
/// <param name="Folders">The folders to mount. An empty list tells the guest to remove all mounts.</param>
public sealed record ShareGrant(
    string Domain,
    string Account,
    string Password,
    IReadOnlyList<string> Hosts,
    IReadOnlyList<GrantedShare> Folders)
{
    /// <summary>A grant with no folders. The guest removes its mounts.</summary>
    public static ShareGrant None { get; } = new(string.Empty, string.Empty, string.Empty, Array.Empty<string>(), Array.Empty<GrantedShare>());
}

/// <summary>
/// One shared folder in a <see cref="ShareGrant"/>.
/// </summary>
/// <param name="Name">The name that the guest shows.</param>
/// <param name="ShareName">The SMB share name on the host.</param>
/// <param name="ReadOnly">True when the share is read-only.</param>
public sealed record GrantedShare(string Name, string ShareName, bool ReadOnly);

/// <summary>
/// What the host knows about a connected guest agent.
/// </summary>
/// <param name="Os">"windows" or "linux".</param>
/// <param name="OsName">The guest operating system, for display.</param>
/// <param name="User">The guest user.</param>
/// <param name="DropFolder">The guest folder for dropped files, or null.</param>
/// <param name="AgentVersion">The agent version.</param>
public sealed record GuestAgentInfo(string Os, string? OsName, string? User, string? DropFolder, string? AgentVersion)
{
    /// <summary>True for a Windows guest.</summary>
    public bool IsWindows => string.Equals(Os, "windows", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// The System.Text.Json source generator context for the protocol. The properties use camel case.
/// Null properties are not written, so the lines stay short.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AgentRequest))]
[JsonSerializable(typeof(AgentResponse))]
internal sealed partial class AgentJsonContext : JsonSerializerContext
{
}
