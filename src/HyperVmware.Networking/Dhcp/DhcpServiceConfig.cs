using System.Text.Json;
using System.Text.Json.Serialization;

namespace HyperVmware.Networking.Dhcp;

/// <summary>
/// The configuration file of the DHCP service. The Virtual Network Editor writes it; the service reads it
/// and reads it again when the file changes.
/// </summary>
public sealed record DhcpServiceConfig
{
    /// <summary>The name of the Windows service.</summary>
    public const string ServiceName = "HyperVmwareDhcp";

    /// <summary>The display name of the Windows service.</summary>
    public const string ServiceDisplayName = "Hyper-VMware DHCP Service";

    /// <summary>The file name of the configuration.</summary>
    public const string ConfigFileName = "dhcp.json";

    /// <summary>The file name of the saved leases.</summary>
    public const string LeasesFileName = "leases.json";

    /// <summary>The version of the file format.</summary>
    public int Version { get; init; } = 1;

    /// <summary>The networks that have DHCP on.</summary>
    public IReadOnlyList<DhcpScopeConfig> Scopes { get; init; } = Array.Empty<DhcpScopeConfig>();

    /// <summary>
    /// Gives the folder of the configuration and the leases: %ProgramData%\Hyper-VMware\DHCP.
    /// </summary>
    /// <returns>The folder path.</returns>
    public static string DefaultFolder() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Hyper-VMware", "DHCP");

    /// <summary>
    /// Writes the configuration as JSON text.
    /// </summary>
    /// <returns>The JSON text.</returns>
    public string ToJson() => JsonSerializer.Serialize(this, DhcpJsonContext.Default.DhcpServiceConfig);

    /// <summary>
    /// Reads a configuration from JSON text.
    /// </summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The configuration. An empty configuration when the text is empty.</returns>
    /// <exception cref="JsonException">The text is not a correct configuration.</exception>
    public static DhcpServiceConfig FromJson(string json) =>
        string.IsNullOrWhiteSpace(json)
            ? new DhcpServiceConfig()
            : JsonSerializer.Deserialize(json, DhcpJsonContext.Default.DhcpServiceConfig) ?? new DhcpServiceConfig();

    /// <summary>
    /// Gives a copy with the scope of one switch set, replaced or removed.
    /// </summary>
    /// <param name="switchId">The switch identifier.</param>
    /// <param name="scope">The new scope, or null to remove the scope of the switch.</param>
    /// <returns>The new configuration.</returns>
    public DhcpServiceConfig WithScope(string switchId, DhcpScopeConfig? scope)
    {
        var scopes = Scopes.Where(s => !string.Equals(s.SwitchId, switchId, StringComparison.OrdinalIgnoreCase)).ToList();
        if (scope is not null)
        {
            scopes.Add(scope);
        }

        return this with { Scopes = scopes };
    }
}

/// <summary>
/// The DHCP configuration of one network.
/// </summary>
/// <param name="SwitchId">The switch GUID.</param>
/// <param name="SwitchName">The switch name, for the log.</param>
/// <param name="Server">The address and prefix of the host adapter. The service listens on this address.</param>
/// <param name="Settings">The DHCP settings.</param>
public sealed record DhcpScopeConfig(
    string SwitchId,
    string SwitchName,
    [property: JsonConverter(typeof(Ipv4SubnetJsonConverter))] Ipv4Subnet Server,
    DhcpScopeSettings Settings);

/// <summary>
/// The saved leases of all networks, keyed by switch identifier.
/// </summary>
public sealed record DhcpLeaseFile
{
    /// <summary>The leases of each switch.</summary>
    public Dictionary<string, IReadOnlyList<DhcpLease>> Scopes { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Writes the leases as JSON text.
    /// </summary>
    /// <returns>The JSON text.</returns>
    public string ToJson() => JsonSerializer.Serialize(this, DhcpJsonContext.Default.DhcpLeaseFile);

    /// <summary>
    /// Reads the leases from JSON text.
    /// </summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The leases. An empty file when the text is empty.</returns>
    /// <exception cref="JsonException">The text is not a correct lease file.</exception>
    public static DhcpLeaseFile FromJson(string json) =>
        string.IsNullOrWhiteSpace(json)
            ? new DhcpLeaseFile()
            : JsonSerializer.Deserialize(json, DhcpJsonContext.Default.DhcpLeaseFile) ?? new DhcpLeaseFile();
}

/// <summary>
/// Writes an IPv4 address (a 32-bit number) as dotted-decimal text, so that a person can read and edit the file.
/// </summary>
public sealed class Ipv4JsonConverter : JsonConverter<uint>
{
    /// <summary>
    /// Reads dotted-decimal text.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="typeToConvert">Not used.</param>
    /// <param name="options">Not used.</param>
    /// <returns>The address.</returns>
    public override uint Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        Ipv4Subnet.TryParseAddress(reader.GetString(), out uint value)
            ? value
            : throw new JsonException($"\"{reader.GetString()}\" is not an IPv4 address.");

    /// <summary>
    /// Writes dotted-decimal text.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The address.</param>
    /// <param name="options">Not used.</param>
    public override void Write(Utf8JsonWriter writer, uint value, JsonSerializerOptions options) =>
        writer.WriteStringValue(Ipv4Subnet.FormatAddress(value));
}

/// <summary>
/// Writes an optional IPv4 address as dotted-decimal text, or null.
/// </summary>
public sealed class NullableIpv4JsonConverter : JsonConverter<uint?>
{
    /// <summary>
    /// Reads dotted-decimal text or null.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="typeToConvert">Not used.</param>
    /// <param name="options">Not used.</param>
    /// <returns>The address, or null.</returns>
    public override uint? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.Null ? null : new Ipv4JsonConverter().Read(ref reader, typeof(uint), options);

    /// <summary>
    /// Writes dotted-decimal text or null.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The address, or null.</param>
    /// <param name="options">Not used.</param>
    public override void Write(Utf8JsonWriter writer, uint? value, JsonSerializerOptions options)
    {
        if (value is uint address)
        {
            writer.WriteStringValue(Ipv4Subnet.FormatAddress(address));
        }
        else
        {
            writer.WriteNullValue();
        }
    }
}

/// <summary>
/// Writes a list of IPv4 addresses as an array of dotted-decimal texts.
/// </summary>
public sealed class Ipv4ListJsonConverter : JsonConverter<IReadOnlyList<uint>>
{
    /// <summary>
    /// Reads an array of dotted-decimal texts.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="typeToConvert">Not used.</param>
    /// <param name="options">Not used.</param>
    /// <returns>The addresses.</returns>
    public override IReadOnlyList<uint> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException("Expected an array of IPv4 addresses.");
        }

        var list = new List<uint>();
        var item = new Ipv4JsonConverter();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            list.Add(item.Read(ref reader, typeof(uint), options));
        }

        return list;
    }

    /// <summary>
    /// Writes an array of dotted-decimal texts.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The addresses.</param>
    /// <param name="options">Not used.</param>
    public override void Write(Utf8JsonWriter writer, IReadOnlyList<uint> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (uint address in value)
        {
            writer.WriteStringValue(Ipv4Subnet.FormatAddress(address));
        }

        writer.WriteEndArray();
    }
}

/// <summary>
/// Writes a subnet as CIDR text with the full address, for example "192.168.100.1/24".
/// </summary>
public sealed class Ipv4SubnetJsonConverter : JsonConverter<Ipv4Subnet>
{
    /// <summary>
    /// Reads CIDR text.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="typeToConvert">Not used.</param>
    /// <param name="options">Not used.</param>
    /// <returns>The subnet.</returns>
    public override Ipv4Subnet Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        Ipv4Subnet.TryParseCidr(reader.GetString(), out Ipv4Subnet value)
            ? value
            : throw new JsonException($"\"{reader.GetString()}\" is not an IPv4 address with a prefix length.");

    /// <summary>
    /// Writes CIDR text.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The subnet.</param>
    /// <param name="options">Not used.</param>
    public override void Write(Utf8JsonWriter writer, Ipv4Subnet value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}

/// <summary>
/// The JSON source generator context of the DHCP files. The service is trimmed, so it cannot use reflection.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(DhcpServiceConfig))]
[JsonSerializable(typeof(DhcpLeaseFile))]
internal sealed partial class DhcpJsonContext : JsonSerializerContext
{
}
