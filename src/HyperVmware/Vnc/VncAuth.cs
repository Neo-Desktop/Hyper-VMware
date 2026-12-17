using System.Security.Cryptography;
using System.Text;

namespace HyperVmware.Vnc;

/// <summary>
/// VNC authentication (RFC 6143, section 7.2.2): the server sends a 16-byte random challenge, and the client
/// sends it back encrypted with DES. The key is the password (8 bytes, padded with zeros) with the bits of each byte reversed.
/// </summary>
/// <remarks>
/// VNC authentication is weak: it uses DES and only the first 8 characters of the password.
/// Use it on a trusted network only, or through a VPN or an SSH tunnel.
/// </remarks>
public static class VncAuth
{
    /// <summary>The largest number of password characters that VNC uses.</summary>
    public const int MaxPasswordLength = 8;

    /// <summary>
    /// Makes a new random challenge.
    /// </summary>
    /// <returns>16 random bytes.</returns>
    public static byte[] NewChallenge() => RandomNumberGenerator.GetBytes(16);

    /// <summary>
    /// Gives the response that a client with the correct password sends.
    /// </summary>
    /// <param name="password">The password. Only the first 8 characters are used.</param>
    /// <param name="challenge">The 16-byte challenge.</param>
    /// <returns>The 16-byte expected response.</returns>
    public static byte[] ExpectedResponse(string password, byte[] challenge)
    {
        byte[] key = new byte[8];
        byte[] text = Encoding.Latin1.GetBytes(password);
        for (int i = 0; i < key.Length && i < text.Length; i++)
        {
            key[i] = ReverseBits(text[i]);
        }

        using DES des = DES.Create();
        des.Key = key;
        return des.EncryptEcb(challenge, PaddingMode.None);
    }

    /// <summary>
    /// Checks a client response in constant time.
    /// </summary>
    /// <param name="password">The password.</param>
    /// <param name="challenge">The challenge that the server sent.</param>
    /// <param name="response">The response that the client sent.</param>
    /// <returns>True when the password is correct.</returns>
    public static bool Verify(string password, byte[] challenge, byte[] response)
    {
        try
        {
            return CryptographicOperations.FixedTimeEquals(ExpectedResponse(password, challenge), response);
        }
        catch (CryptographicException)
        {
            // DES refuses some weak keys. Such a password cannot be used.
            return false;
        }
    }

    /// <summary>
    /// Reverses the order of the bits in a byte.
    /// </summary>
    /// <param name="b">The byte.</param>
    /// <returns>The byte with its bits reversed.</returns>
    private static byte ReverseBits(byte b)
    {
        int r = 0;
        for (int i = 0; i < 8; i++)
        {
            r = (r << 1) | ((b >> i) & 1);
        }

        return (byte)r;
    }
}
