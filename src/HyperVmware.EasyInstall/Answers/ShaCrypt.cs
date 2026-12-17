using System.Buffers;
using System.Security.Cryptography;
using System.Text;

namespace HyperVmware.EasyInstall.Answers;

/// <summary>
/// Makes SHA-512 crypt password hashes ("$6$salt$hash"), as glibc crypt(3) and "openssl passwd -6" do.
/// Linux installers accept these hashes, so that the answer files do not contain the clear password.
/// </summary>
/// <remarks>
/// The algorithm is the one of Ulrich Drepper, "Unix crypt using SHA-256 and SHA-512".
/// The method uses one hash buffer for all rounds, so that 5000 rounds do not allocate memory for each round.
/// </remarks>
public static class ShaCrypt
{
    /// <summary>The number of rounds that the algorithm uses when the hash does not give a number.</summary>
    public const int DefaultRounds = 5000;

    /// <summary>The maximum salt length of the algorithm.</summary>
    public const int MaxSaltLength = 16;

    private const int HashSize = 64;
    private const string Alphabet = "./0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    /// <summary>
    /// The byte order of the output. Each group of three bytes makes four characters. The last byte makes two characters.
    /// </summary>
    private static readonly byte[] Order =
    {
        0, 21, 42, 22, 43, 1, 44, 2, 23, 3, 24, 45, 25, 46, 4, 47, 5, 26, 6, 27, 48,
        28, 49, 7, 50, 8, 29, 9, 30, 51, 31, 52, 10, 53, 11, 32, 12, 33, 54, 34, 55, 13,
        56, 14, 35, 15, 36, 57, 37, 58, 16, 59, 17, 38, 18, 39, 60, 40, 61, 19, 62, 20, 41,
    };

    /// <summary>
    /// Makes a hash with a new random salt of 16 characters.
    /// </summary>
    /// <param name="password">The password.</param>
    /// <returns>The hash, for example "$6$Wn0...$Q1...".</returns>
    public static string Hash(string password) => Hash(password, NewSalt());

    /// <summary>
    /// Makes a hash with a given salt and the default number of rounds.
    /// </summary>
    /// <param name="password">The password.</param>
    /// <param name="salt">The salt. The method uses only the first 16 characters.</param>
    /// <returns>The hash in the form "$6$salt$hash".</returns>
    public static string Hash(string password, string salt)
    {
        byte[] key = Encoding.UTF8.GetBytes(password);
        string usedSalt = salt.Length > MaxSaltLength ? salt[..MaxSaltLength] : salt;
        byte[] saltBytes = Encoding.UTF8.GetBytes(usedSalt);
        return "$6$" + usedSalt + "$" + Encode(Compute(key, saltBytes, DefaultRounds));
    }

    /// <summary>
    /// Makes a random salt of 16 characters from the crypt alphabet.
    /// </summary>
    /// <returns>The salt.</returns>
    public static string NewSalt() => RandomNumberGenerator.GetString(Alphabet, MaxSaltLength);

    /// <summary>
    /// Calculates the 64-byte SHA-512 crypt digest.
    /// </summary>
    /// <param name="key">The password bytes.</param>
    /// <param name="salt">The salt bytes.</param>
    /// <param name="rounds">The number of rounds.</param>
    /// <returns>The digest.</returns>
    internal static byte[] Compute(byte[] key, byte[] salt, int rounds)
    {
        // Digest B: key, salt, key.
        byte[] b = Sha(Concat(key, salt, key));

        // Digest A: key, salt, B repeated for the key length, then B or key for each bit of the key length.
        var a = new List<byte>(key.Length * 4 + salt.Length + HashSize * 2);
        a.AddRange(key);
        a.AddRange(salt);
        AddRepeated(a, b, key.Length);
        for (int i = key.Length; i > 0; i >>= 1)
        {
            a.AddRange((i & 1) != 0 ? b : key);
        }

        byte[] c = Sha(a.ToArray());

        // Sequence P: the key repeated key-length times, hashed, then cut to the key length.
        byte[] p = Repeat(Sha(RepeatBytes(key, key.Length)), key.Length);

        // Sequence S: the salt repeated (16 + first byte of A) times, hashed, then cut to the salt length.
        byte[] s = Repeat(Sha(RepeatBytes(salt, 16 + c[0])), salt.Length);

        // The rounds. One buffer holds the input of each round: at most C (or P), S, P, P (or C).
        int maxInput = Math.Max(HashSize, p.Length) * 3 + s.Length;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(maxInput);
        try
        {
            for (int round = 0; round < rounds; round++)
            {
                int length = 0;
                bool odd = (round & 1) != 0;
                length = Append(buffer, length, odd ? p : c);
                if (round % 3 != 0)
                {
                    length = Append(buffer, length, s);
                }

                if (round % 7 != 0)
                {
                    length = Append(buffer, length, p);
                }

                length = Append(buffer, length, odd ? c : p);
                SHA512.HashData(buffer.AsSpan(0, length), c);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }

        return c;
    }

    /// <summary>
    /// Changes the digest to the 86 characters of the crypt output.
    /// </summary>
    /// <param name="digest">The 64-byte digest.</param>
    /// <returns>The text.</returns>
    private static string Encode(byte[] digest)
    {
        var text = new StringBuilder(86);
        for (int i = 0; i < 63; i += 3)
        {
            Append24(text, digest[Order[i]], digest[Order[i + 1]], digest[Order[i + 2]], 4);
        }

        Append24(text, 0, 0, digest[63], 2);
        return text.ToString();
    }

    /// <summary>
    /// Adds the characters of a 24-bit value, the low 6 bits first.
    /// </summary>
    /// <param name="text">The output.</param>
    /// <param name="b2">The high byte.</param>
    /// <param name="b1">The middle byte.</param>
    /// <param name="b0">The low byte.</param>
    /// <param name="count">The number of characters to add.</param>
    private static void Append24(StringBuilder text, byte b2, byte b1, byte b0, int count)
    {
        int w = (b2 << 16) | (b1 << 8) | b0;
        for (int i = 0; i < count; i++)
        {
            text.Append(Alphabet[w & 0x3F]);
            w >>= 6;
        }
    }

    /// <summary>
    /// Copies data into the round buffer.
    /// </summary>
    /// <param name="buffer">The round buffer.</param>
    /// <param name="length">The length that is used.</param>
    /// <param name="data">The data to add.</param>
    /// <returns>The new length.</returns>
    private static int Append(byte[] buffer, int length, byte[] data)
    {
        data.CopyTo(buffer, length);
        return length + data.Length;
    }

    /// <summary>
    /// Gives the SHA-512 hash of data.
    /// </summary>
    /// <param name="data">The data.</param>
    /// <returns>The 64-byte hash.</returns>
    private static byte[] Sha(byte[] data) => SHA512.HashData(data);

    /// <summary>
    /// Joins byte arrays.
    /// </summary>
    /// <param name="parts">The arrays.</param>
    /// <returns>One array with all the bytes.</returns>
    private static byte[] Concat(params byte[][] parts)
    {
        byte[] result = new byte[parts.Sum(p => p.Length)];
        int offset = 0;
        foreach (byte[] part in parts)
        {
            part.CopyTo(result, offset);
            offset += part.Length;
        }

        return result;
    }

    /// <summary>
    /// Adds a digest to a list again and again until the list has a number of more bytes.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="digest">The digest.</param>
    /// <param name="count">The number of bytes to add.</param>
    private static void AddRepeated(List<byte> list, byte[] digest, int count)
    {
        for (int left = count; left > 0; left -= HashSize)
        {
            list.AddRange(left >= HashSize ? digest : digest[..left]);
        }
    }

    /// <summary>
    /// Makes an array of a given length from a digest repeated again and again.
    /// </summary>
    /// <param name="digest">The digest.</param>
    /// <param name="length">The length of the result.</param>
    /// <returns>The array.</returns>
    private static byte[] Repeat(byte[] digest, int length)
    {
        byte[] result = new byte[length];
        for (int i = 0; i < length; i++)
        {
            result[i] = digest[i % HashSize];
        }

        return result;
    }

    /// <summary>
    /// Makes an array that holds data a number of times.
    /// </summary>
    /// <param name="data">The data.</param>
    /// <param name="times">The number of times.</param>
    /// <returns>The array.</returns>
    private static byte[] RepeatBytes(byte[] data, int times)
    {
        byte[] result = new byte[data.Length * times];
        for (int i = 0; i < times; i++)
        {
            data.CopyTo(result, i * data.Length);
        }

        return result;
    }
}
