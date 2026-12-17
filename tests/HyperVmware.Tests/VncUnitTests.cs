using HyperVmware.Vnc;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Unit tests for the VNC building blocks: authentication, pixel formats and key mapping.
/// </summary>
public class VncUnitTests
{
    /// <summary>
    /// Checks the VNC DES response against a value from an independent implementation
    /// (Python "cryptography", single DES with bit-reversed key bytes).
    /// </summary>
    [Fact]
    public void AuthResponseMatchesReferenceVector()
    {
        byte[] challenge = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();
        byte[] response = VncAuth.ExpectedResponse("secret", challenge);
        Assert.Equal("ee22539f33a5983ec12f9c2edbc995dd", Convert.ToHexString(response).ToLowerInvariant());
    }

    /// <summary>
    /// Checks that a wrong password does not pass.
    /// </summary>
    [Fact]
    public void AuthRejectsWrongPassword()
    {
        byte[] challenge = VncAuth.NewChallenge();
        byte[] response = VncAuth.ExpectedResponse("secret", challenge);
        Assert.True(VncAuth.Verify("secret", challenge, response));
        Assert.False(VncAuth.Verify("other", challenge, response));
    }

    /// <summary>
    /// Checks that the native format copies pixels without change.
    /// </summary>
    [Fact]
    public void NativeFormatCopiesPixels()
    {
        uint[] frame = { 0x00112233, 0x00445566 };
        byte[] output = new byte[8];
        RfbPixelFormat.Native.WriteRect(frame, 2, 0, 0, 2, 1, output);
        Assert.Equal(new byte[] { 0x33, 0x22, 0x11, 0, 0x66, 0x55, 0x44, 0 }, output);
    }

    /// <summary>
    /// Checks the conversion to a 16-bit RGB 565 little-endian client format.
    /// </summary>
    [Fact]
    public void Rgb565FormatConvertsPixels()
    {
        var format = new RfbPixelFormat(16, 16, false, true, 31, 63, 31, 11, 5, 0);
        uint[] frame = { 0x00FF0000, 0x0000FF00, 0x000000FF };
        byte[] output = new byte[6];
        format.WriteRect(frame, 3, 0, 0, 3, 1, output);
        Assert.Equal(new byte[] { 0x00, 0xF8, 0xE0, 0x07, 0x1F, 0x00 }, output);
    }

    /// <summary>
    /// Checks the mapping of common keysyms to virtual-key codes.
    /// </summary>
    /// <param name="keysym">The X11 keysym.</param>
    /// <param name="virtualKey">The expected virtual-key code.</param>
    [Theory]
    [InlineData(0x61u, 0x41)]
    [InlineData(0x5Au, 0x5A)]
    [InlineData(0x31u, 0x31)]
    [InlineData(0xFF0Du, 0x0D)]
    [InlineData(0xFFBEu, 0x70)]
    [InlineData(0xFFC9u, 0x7B)]
    [InlineData(0xFFE1u, 0xA0)]
    [InlineData(0xFF51u, 0x25)]
    public void KeysymMapsToVirtualKey(uint keysym, int virtualKey)
    {
        Assert.Equal(virtualKey, KeysymMap.ToVirtualKey(keysym));
    }
}
