using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using LagerFlow.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace LagerFlow.Infrastructure.Security;

public class MfaOptions
{
    public const string SectionName = "Mfa";

    /// <summary>Base64 of 32 random bytes (AES-256). Comes from the environment, like the JWT key.</summary>
    [Required] public string EncryptionKey { get; init; } = null!;
}

/// <summary>
/// AES-256-GCM: authenticated encryption, so a tampered value fails to decrypt instead of
/// silently producing garbage. Format: "v1." + base64(nonce | tag | ciphertext).
/// The version prefix leaves room for key rotation later.
/// </summary>
/// <remarks>
/// I chose this over ASP.NET Data Protection on purpose: Data Protection keeps its key ring
/// next to the data (or in the container, where a redeploy loses it and every 2FA secret with it).
/// A key from the environment / Key Vault is separate from the database and survives redeploys.
/// </remarks>
public class AesGcmSecretProtector : ISecretProtector
{
    private const string Version = "v1.";
    private const int NonceSize = 12, TagSize = 16;
    private readonly byte[] _key;

    public AesGcmSecretProtector(IOptions<MfaOptions> options)
    {
        try { _key = Convert.FromBase64String(options.Value.EncryptionKey); }
        catch (FormatException) { throw new InvalidOperationException("Mfa:EncryptionKey must be base64."); }
        if (_key.Length != 32) throw new InvalidOperationException("Mfa:EncryptionKey must be 32 bytes (base64 of 256 bits).");
    }

    public string Protect(string plaintext)
    {
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var output = new byte[NonceSize + TagSize + plain.Length];
        var nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce); // never reuse a nonce with the same key in GCM

        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plain, output.AsSpan(NonceSize + TagSize), output.AsSpan(NonceSize, TagSize));
        return Version + Convert.ToBase64String(output);
    }

    public string Unprotect(string protectedValue)
    {
        if (!protectedValue.StartsWith(Version)) throw new CryptographicException("Unknown secret format.");
        var data = Convert.FromBase64String(protectedValue[Version.Length..]);
        var plain = new byte[data.Length - NonceSize - TagSize];

        using var aes = new AesGcm(_key, TagSize);
        aes.Decrypt(data.AsSpan(0, NonceSize), data.AsSpan(NonceSize + TagSize), data.AsSpan(NonceSize, TagSize), plain);
        return Encoding.UTF8.GetString(plain);
    }
}
