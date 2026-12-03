using System.Security.Cryptography;
using LagerFlow.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace LagerFlow.UnitTests.Security;

public class SecretProtectorTests
{
    private static AesGcmSecretProtector Create(byte[]? key = null) =>
        new(Options.Create(new MfaOptions { EncryptionKey = Convert.ToBase64String(key ?? RandomNumberGenerator.GetBytes(32)) }));

    [Fact]
    public void Round_trips_and_uses_a_fresh_nonce_each_time()
    {
        var protector = Create();
        var a = protector.Protect("JBSWY3DPEHPK3PXP");
        var b = protector.Protect("JBSWY3DPEHPK3PXP");

        Assert.NotEqual(a, b); // same input, different ciphertext
        Assert.Equal("JBSWY3DPEHPK3PXP", protector.Unprotect(a));
    }

    [Fact]
    public void Tampered_ciphertext_is_rejected()
    {
        var protector = Create();
        var bytes = Convert.FromBase64String(protector.Protect("secret")[3..]);
        bytes[^1] ^= 1;

        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect("v1." + Convert.ToBase64String(bytes)));
    }

    [Fact]
    public void A_different_key_cannot_decrypt() =>
        Assert.ThrowsAny<CryptographicException>(() => Create().Unprotect(Create().Protect("secret")));

    [Fact]
    public void Refuses_a_short_key() =>
        Assert.Throws<InvalidOperationException>(() => Create(new byte[16]));
}
