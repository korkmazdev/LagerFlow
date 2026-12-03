using LagerFlow.Application.Auth;

namespace LagerFlow.UnitTests.Security;

public class TotpTests
{
    // RFC 6238 appendix B uses the ASCII secret "12345678901234567890" (here Base32 encoded).
    // The RFC lists 8-digit codes; we use 6 digits, which are the last 6 of those.
    private const string RfcSecret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

    [Theory]
    [InlineData(59L, "287082")]
    [InlineData(1111111109L, "081804")]
    [InlineData(1234567890L, "005924")]
    [InlineData(2000000000L, "279037")]
    public void Matches_the_RFC_6238_test_vectors(long unixSeconds, string expected)
    {
        var step = Totp.StepAt(DateTime.UnixEpoch.AddSeconds(unixSeconds));
        Assert.Equal(expected, Totp.Code(RfcSecret, step));
    }

    [Fact]
    public void Accepts_one_step_of_clock_drift_but_not_more()
    {
        var now = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);
        var secret = Totp.GenerateSecret();
        var step = Totp.StepAt(now);

        Assert.Equal(step - 1, Totp.Verify(secret, Totp.Code(secret, step - 1), now));
        Assert.Equal(step + 1, Totp.Verify(secret, Totp.Code(secret, step + 1), now));
        Assert.Null(Totp.Verify(secret, Totp.Code(secret, step - 2), now));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("abcdef")]
    [InlineData("1234567")]
    public void Rejects_malformed_codes(string code) =>
        Assert.Null(Totp.Verify(Totp.GenerateSecret(), code, DateTime.UtcNow));

    [Fact]
    public void Generated_secret_is_160_bits_of_base32() =>
        Assert.Matches("^[A-Z2-7]{32}$", Totp.GenerateSecret());
}
