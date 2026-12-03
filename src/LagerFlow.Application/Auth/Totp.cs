using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace LagerFlow.Application.Auth;

/// <summary>
/// RFC 6238 time-based one-time passwords (what Google/Microsoft Authenticator use):
/// HMAC-SHA1 over the number of 30 s steps since the Unix epoch, truncated to 6 digits.
/// Small enough to write by hand, which beats pulling in a package for it.
/// </summary>
public static class Totp
{
    public const int Digits = 6;
    public static readonly TimeSpan Step = TimeSpan.FromSeconds(30);

    /// <summary>160-bit secret (the size RFC 4226 recommends), Base32 encoded for authenticator apps.</summary>
    public static string GenerateSecret() => Base32Encode(RandomNumberGenerator.GetBytes(20));

    public static long StepAt(DateTime utc) => (long)((utc - DateTime.UnixEpoch).TotalSeconds / Step.TotalSeconds);

    public static string Code(string base32Secret, long step)
    {
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);
        var hash = HMACSHA1.HashData(Base32Decode(base32Secret), counter);

        // "dynamic truncation" from RFC 4226 section 5.3
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6");
    }

    /// <summary>
    /// Checks the code against the current step and one step either side, to allow for
    /// clock drift on the phone. Returns the matching step (for replay protection) or null.
    /// </summary>
    public static long? Verify(string base32Secret, string code, DateTime nowUtc)
    {
        code = code.Replace(" ", "");
        if (code.Length != Digits || !code.All(char.IsAsciiDigit)) return null;

        var current = StepAt(nowUtc);
        for (var step = current - 1; step <= current + 1; step++)
        {
            // constant-time compare, so response timing doesn't leak how many digits matched
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Code(base32Secret, step)), Encoding.ASCII.GetBytes(code)))
                return step;
        }
        return null;
    }

    /// <summary>The otpauth:// URI that authenticator apps read from the QR code.</summary>
    public static string ProvisioningUri(string issuer, string account, string base32Secret) =>
        $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(account)}" +
        $"?secret={base32Secret}&issuer={Uri.EscapeDataString(issuer)}&digits={Digits}&period={(int)Step.TotalSeconds}";

    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    internal static string Base32Encode(byte[] data)
    {
        var sb = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                sb.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }
        if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }

    internal static byte[] Base32Decode(string input)
    {
        var clean = input.TrimEnd('=').Replace(" ", "").ToUpperInvariant();
        var output = new List<byte>(clean.Length * 5 / 8);
        int buffer = 0, bits = 0;
        foreach (var c in clean)
        {
            var value = Alphabet.IndexOf(c);
            if (value < 0) throw new FormatException("Invalid Base32 character.");
            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits >= 8)
            {
                output.Add((byte)(buffer >> (bits - 8)));
                bits -= 8;
            }
        }
        return output.ToArray();
    }
}
