namespace HyperVmware.Usb;

/// <summary>
/// Checks USB/IP bus IDs. A bus ID has the form "bus-port", for example "1-4". usbipd-win uses numbers from 1 to 99.
/// </summary>
/// <remarks>
/// The application puts bus IDs in command lines and in guest scripts. Thus, it accepts only this strict form.
/// </remarks>
public static class UsbBusId
{
    /// <summary>
    /// Gives true when the text is a valid bus ID.
    /// </summary>
    /// <param name="text">The text to check.</param>
    /// <returns>True for the form "bus-port" with numbers from 1 to 99 and no leading zeros.</returns>
    public static bool IsValid(ReadOnlySpan<char> text)
    {
        int dash = text.IndexOf('-');
        return dash > 0 && IsPart(text[..dash]) && IsPart(text[(dash + 1)..]);
    }

    /// <summary>
    /// Stops the operation when the text is not a valid bus ID.
    /// </summary>
    /// <param name="busId">The bus ID to check.</param>
    /// <exception cref="ArgumentException">The bus ID is not valid.</exception>
    public static void Validate(string? busId)
    {
        if (busId is null || !IsValid(busId))
        {
            throw new ArgumentException($"\"{busId}\" is not a valid USB bus ID. The form is \"bus-port\", for example \"1-4\".", nameof(busId));
        }
    }

    /// <summary>
    /// Gives true when the text is a number from 1 to 99 without a leading zero.
    /// </summary>
    /// <param name="part">One half of a bus ID.</param>
    /// <returns>True when the part is valid.</returns>
    private static bool IsPart(ReadOnlySpan<char> part) => part.Length switch
    {
        1 => part[0] is >= '1' and <= '9',
        2 => part[0] is >= '1' and <= '9' && part[1] is >= '0' and <= '9',
        _ => false,
    };
}
