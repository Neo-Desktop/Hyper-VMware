using System.Buffers;
using System.Net;
using System.Text;
using System.Text.Json;

namespace HyperVmware.Usb;

/// <summary>
/// Reads the JSON output of the <c>usbipd state</c> command (usbipd-win 2.2 and later).
/// </summary>
/// <remarks>
/// <para>The application does not link the usbipd-win automation library, because that library has the GPL-3.0 license.
/// This parser reads the documented JSON form: <c>{"Devices":[{"BusId":"1-4","ClientIPAddress":null,"Description":"...",
/// "InstanceId":"USB\\VID_...","IsForced":false,"PersistedGuid":null,"StubInstanceId":null}]}</c>.</para>
/// <para>Property names are compared without case. Unknown properties are ignored, so that newer usbipd-win versions work.</para>
/// <para>The parser uses <see cref="Utf8JsonReader"/> in one pass. It does not make a document tree.</para>
/// </remarks>
public static class UsbipdStateParser
{
    /// <summary>
    /// Reads the devices from the JSON text.
    /// </summary>
    /// <param name="json">The output of <c>usbipd state</c>.</param>
    /// <returns>The devices, in the order of the JSON text.</returns>
    /// <exception cref="UsbPassthroughException">The text is not valid usbipd state JSON.</exception>
    public static IReadOnlyList<UsbDevice> Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        // Use a pooled buffer for the UTF-8 copy. The output of "usbipd state" is a few kilobytes.
        byte[] buffer = ArrayPool<byte>.Shared.Rent(Encoding.UTF8.GetMaxByteCount(json.Length));
        try
        {
            int length = Encoding.UTF8.GetBytes(json, buffer);
            return Parse(buffer.AsSpan(0, length));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Reads the devices from UTF-8 JSON bytes.
    /// </summary>
    /// <param name="utf8Json">The output of <c>usbipd state</c> as UTF-8.</param>
    /// <returns>The devices, in the order of the JSON text.</returns>
    /// <exception cref="UsbPassthroughException">The bytes are not valid usbipd state JSON.</exception>
    public static IReadOnlyList<UsbDevice> Parse(ReadOnlySpan<byte> utf8Json)
    {
        var devices = new List<UsbDevice>();
        var reader = new Utf8JsonReader(utf8Json, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });

        try
        {
            Expect(ref reader, JsonTokenType.StartObject);
            bool found = false;
            while (Read(ref reader) && reader.TokenType == JsonTokenType.PropertyName)
            {
                if (NameIs(ref reader, "devices"u8))
                {
                    found = true;
                    Read(ref reader);
                    if (reader.TokenType == JsonTokenType.Null)
                    {
                        continue;
                    }

                    if (reader.TokenType != JsonTokenType.StartArray)
                    {
                        throw new JsonException("Devices is not an array.");
                    }

                    while (Read(ref reader) && reader.TokenType != JsonTokenType.EndArray)
                    {
                        devices.Add(ReadDevice(ref reader));
                    }
                }
                else
                {
                    Read(ref reader);
                    reader.Skip();
                }
            }

            if (!found)
            {
                throw new JsonException("The Devices property is missing.");
            }
        }
        catch (JsonException ex)
        {
            throw new UsbPassthroughException($"The output of \"usbipd state\" is not in the expected form: {ex.Message}", ex);
        }

        return devices;
    }

    /// <summary>
    /// Reads one device object. The reader is on the StartObject token at the start, and on the EndObject token at the end.
    /// </summary>
    /// <param name="reader">The JSON reader.</param>
    /// <returns>The device.</returns>
    private static UsbDevice ReadDevice(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("A device is not an object.");
        }

        string? busId = null;
        string description = string.Empty;
        string instanceId = string.Empty;
        bool isForced = false;
        bool isShared = false;
        IPAddress? client = null;

        while (Read(ref reader) && reader.TokenType == JsonTokenType.PropertyName)
        {
            Property property = Identify(ref reader);
            Read(ref reader);
            switch (property)
            {
                case Property.BusId:
                    busId = ReadString(ref reader);
                    if (busId is not null && !UsbBusId.IsValid(busId))
                    {
                        // "IncompatibleHub" and other special values: the device cannot be shared.
                        busId = null;
                    }

                    break;
                case Property.Description:
                    description = ReadString(ref reader) ?? string.Empty;
                    break;
                case Property.InstanceId:
                    instanceId = ReadString(ref reader) ?? string.Empty;
                    break;
                case Property.IsForced:
                    isForced = reader.TokenType == JsonTokenType.True;
                    break;
                case Property.PersistedGuid:
                    isShared = reader.TokenType == JsonTokenType.String;
                    break;
                case Property.ClientIPAddress:
                    string? text = ReadString(ref reader);
                    client = text is not null && IPAddress.TryParse(text, out IPAddress? address) ? address : null;
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        return new UsbDevice(busId, description, instanceId, isShared, isForced, client);
    }

    /// <summary>The device properties that the parser reads.</summary>
    private enum Property
    {
        /// <summary>A property that the parser ignores.</summary>
        Other,

        /// <summary>BusId.</summary>
        BusId,

        /// <summary>Description.</summary>
        Description,

        /// <summary>InstanceId.</summary>
        InstanceId,

        /// <summary>IsForced.</summary>
        IsForced,

        /// <summary>PersistedGuid.</summary>
        PersistedGuid,

        /// <summary>ClientIPAddress.</summary>
        ClientIPAddress,
    }

    /// <summary>
    /// Identifies a device property name without a string allocation.
    /// </summary>
    /// <param name="reader">The JSON reader, on a PropertyName token.</param>
    /// <returns>The property, or <see cref="Property.Other"/>.</returns>
    private static Property Identify(ref Utf8JsonReader reader) =>
        NameIs(ref reader, "busid"u8) ? Property.BusId
        : NameIs(ref reader, "description"u8) ? Property.Description
        : NameIs(ref reader, "instanceid"u8) ? Property.InstanceId
        : NameIs(ref reader, "isforced"u8) ? Property.IsForced
        : NameIs(ref reader, "persistedguid"u8) ? Property.PersistedGuid
        : NameIs(ref reader, "clientipaddress"u8) ? Property.ClientIPAddress
        : Property.Other;

    /// <summary>
    /// Compares the current property name with an ASCII name, without case.
    /// </summary>
    /// <param name="reader">The JSON reader, on a PropertyName token.</param>
    /// <param name="lowerName">The name in lowercase ASCII.</param>
    /// <returns>True when the names are equal without case.</returns>
    private static bool NameIs(ref Utf8JsonReader reader, ReadOnlySpan<byte> lowerName)
    {
        if (reader.ValueIsEscaped || reader.HasValueSequence)
        {
            // Rare: escaped names. Compare the unescaped text.
            return Ascii.EqualsIgnoreCase(reader.GetString(), Encoding.ASCII.GetString(lowerName));
        }

        return Ascii.EqualsIgnoreCase(reader.ValueSpan, lowerName);
    }

    /// <summary>
    /// Reads a string or null value.
    /// </summary>
    /// <param name="reader">The JSON reader, on the value token.</param>
    /// <returns>The string, or null for a JSON null.</returns>
    private static string? ReadString(ref Utf8JsonReader reader) => reader.TokenType switch
    {
        JsonTokenType.String => reader.GetString(),
        JsonTokenType.Null => null,
        _ => throw new JsonException($"Expected a string, found {reader.TokenType}."),
    };

    /// <summary>
    /// Reads the next token and stops the operation at the end of the data.
    /// </summary>
    /// <param name="reader">The JSON reader.</param>
    /// <returns>Always true.</returns>
    private static bool Read(ref Utf8JsonReader reader)
    {
        if (!reader.Read())
        {
            throw new JsonException("The JSON text ends too early.");
        }

        return true;
    }

    /// <summary>
    /// Reads the next token and checks its type.
    /// </summary>
    /// <param name="reader">The JSON reader.</param>
    /// <param name="type">The necessary token type.</param>
    private static void Expect(ref Utf8JsonReader reader, JsonTokenType type)
    {
        Read(ref reader);
        if (reader.TokenType != type)
        {
            throw new JsonException($"Expected {type}, found {reader.TokenType}.");
        }
    }
}
