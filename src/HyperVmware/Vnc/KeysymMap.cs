using System.Collections.Frozen;
using System.Runtime.InteropServices;

namespace HyperVmware.Vnc;

/// <summary>
/// Changes X11 keysyms (which VNC clients send) to Windows virtual-key codes (which Hyper-V accepts).
/// </summary>
public static class KeysymMap
{
    /// <summary>The keysyms for keys that are not characters.</summary>
    private static readonly FrozenDictionary<uint, int> Special = new Dictionary<uint, int>
    {
        [0xFF08] = 0x08, // BackSpace
        [0xFF09] = 0x09, // Tab
        [0xFF0D] = 0x0D, // Return
        [0xFF13] = 0x13, // Pause
        [0xFF14] = 0x91, // Scroll_Lock
        [0xFF15] = 0x2C, // Sys_Req
        [0xFF1B] = 0x1B, // Escape
        [0xFF50] = 0x24, // Home
        [0xFF51] = 0x25, // Left
        [0xFF52] = 0x26, // Up
        [0xFF53] = 0x27, // Right
        [0xFF54] = 0x28, // Down
        [0xFF55] = 0x21, // Page_Up
        [0xFF56] = 0x22, // Page_Down
        [0xFF57] = 0x23, // End
        [0xFF61] = 0x2C, // Print
        [0xFF63] = 0x2D, // Insert
        [0xFF67] = 0x5D, // Menu
        [0xFF7F] = 0x90, // Num_Lock
        [0xFF8D] = 0x0D, // KP_Enter
        [0xFF95] = 0x24, // KP_Home
        [0xFF96] = 0x25, // KP_Left
        [0xFF97] = 0x26, // KP_Up
        [0xFF98] = 0x27, // KP_Right
        [0xFF99] = 0x28, // KP_Down
        [0xFF9A] = 0x21, // KP_Page_Up
        [0xFF9B] = 0x22, // KP_Page_Down
        [0xFF9C] = 0x23, // KP_End
        [0xFF9E] = 0x2D, // KP_Insert
        [0xFF9F] = 0x2E, // KP_Delete
        [0xFFAA] = 0x6A, // KP_Multiply
        [0xFFAB] = 0x6B, // KP_Add
        [0xFFAD] = 0x6D, // KP_Subtract
        [0xFFAE] = 0x6E, // KP_Decimal
        [0xFFAF] = 0x6F, // KP_Divide
        [0xFFE1] = 0xA0, // Shift_L
        [0xFFE2] = 0xA1, // Shift_R
        [0xFFE3] = 0xA2, // Control_L
        [0xFFE4] = 0xA3, // Control_R
        [0xFFE5] = 0x14, // Caps_Lock
        [0xFFE7] = 0x5B, // Meta_L
        [0xFFE8] = 0x5C, // Meta_R
        [0xFFE9] = 0xA4, // Alt_L
        [0xFFEA] = 0xA5, // Alt_R
        [0xFFEB] = 0x5B, // Super_L
        [0xFFEC] = 0x5C, // Super_R
        [0xFFFF] = 0x2E, // Delete
        [0xFE03] = 0xA5, // ISO_Level3_Shift (AltGr)
    }.ToFrozenDictionary();

    /// <summary>
    /// Gives the virtual-key code for a keysym.
    /// </summary>
    /// <param name="keysym">The X11 keysym.</param>
    /// <returns>The virtual-key code, or 0 when there is no match.</returns>
    public static int ToVirtualKey(uint keysym)
    {
        if (Special.TryGetValue(keysym, out int vk))
        {
            return vk;
        }

        // F1 to F24.
        if (keysym is >= 0xFFBE and <= 0xFFD5)
        {
            return 0x70 + (int)(keysym - 0xFFBE);
        }

        // Keypad digits.
        if (keysym is >= 0xFFB0 and <= 0xFFB9)
        {
            return 0x60 + (int)(keysym - 0xFFB0);
        }

        // Letters and digits have the same code in both systems (upper-case letters).
        if (keysym is >= 'a' and <= 'z')
        {
            return (int)(keysym - 'a' + 'A');
        }

        if (keysym is >= 'A' and <= 'Z' or >= '0' and <= '9' or ' ')
        {
            return (int)keysym;
        }

        // Other Latin-1 characters and Unicode keysyms (0x01000000 + code point): ask the keyboard layout.
        uint codePoint = keysym >= 0x01000000 ? keysym - 0x01000000 : keysym;
        if (codePoint is > 0 and <= 0xFFFF)
        {
            short result = VkKeyScanW((char)codePoint);
            if (result != -1)
            {
                return result & 0xFF;
            }
        }

        return 0;
    }

    /// <summary>
    /// Gives the virtual-key code and the shift state for a character in the current keyboard layout.
    /// </summary>
    /// <param name="ch">The character.</param>
    /// <returns>The virtual-key code in the low byte and the shift state in the high byte, or -1.</returns>
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern short VkKeyScanW(char ch);
}
