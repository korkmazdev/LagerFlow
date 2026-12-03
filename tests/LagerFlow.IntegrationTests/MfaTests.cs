using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using LagerFlow.Application.Auth;
using LagerFlow.Application.Users;
using LagerFlow.Domain.Users;

namespace LagerFlow.IntegrationTests;

[Collection(nameof(ApiCollection))]
public class MfaTests(ApiFactory factory)
{
    private const string Password = "a-long-enough-password";

    private sealed record Setup(string Secret, string OtpAuthUri, string QrCodeDataUri);
    private sealed record Challenge(bool MfaRequired, string ChallengeToken);
    private sealed record Users(List<UserDto> Items);

    /// <summary>Registers a user and turns on 2FA. Returns email, secret and recovery codes.</summary>
    private async Task<(string Email, string Secret, List<string> Codes)> UserWithMfaAsync()
    {
        var (client, email) = await factory.CreateUserClientAsync();

        var setup = await (await client.PostAsync("/api/auth/mfa/setup", null)).Content.ReadFromJsonAsync<Setup>();
        Assert.StartsWith("otpauth://totp/LagerFlow:", setup!.OtpAuthUri);
        Assert.StartsWith("data:image/png;base64,", setup.QrCodeDataUri);

        var enable = await client.PostAsJsonAsync("/api/auth/mfa/enable", new MfaCodeRequest(CurrentCode(setup.Secret)));
        enable.EnsureSuccessStatusCode();
        var codes = (await enable.Content.ReadFromJsonAsync<RecoveryCodesResponse>())!.RecoveryCodes.ToList();
        return (email, setup.Secret, codes);
    }

    private static string CurrentCode(string secret, int stepOffset = 0) =>
        Totp.Code(secret, Totp.StepAt(DateTime.UtcNow) + stepOffset);

    private async Task<Challenge> PasswordStepAsync(string email)
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));
        response.EnsureSuccessStatusCode();
        Assert.False(response.Headers.Contains("Set-Cookie")); // no session before the second factor
        var challenge = await response.Content.ReadFromJsonAsync<Challenge>();
        Assert.True(challenge!.MfaRequired);
        return challenge;
    }

    private Task<HttpResponseMessage> VerifyAsync(Challenge c, string code) =>
        factory.CreateClient().PostAsJsonAsync("/api/auth/mfa/verify", new MfaVerifyRequest(c.ChallengeToken, code));

    [Fact]
    public async Task Login_with_2fa_needs_a_code_after_the_password()
    {
        var (email, secret, _) = await UserWithMfaAsync();
        var challenge = await PasswordStepAsync(email);

        // the code used to enable 2FA is spent, so use the next step's code (within the drift window)
        var response = await VerifyAsync(challenge, CurrentCode(secret, +1));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(email, (await response.Content.ReadFromJsonAsync<AuthResponse>())!.Email);
    }

    [Fact]
    public async Task The_same_code_cannot_be_used_twice()
    {
        var (email, secret, _) = await UserWithMfaAsync();
        var code = CurrentCode(secret, +1);

        Assert.Equal(HttpStatusCode.OK, (await VerifyAsync(await PasswordStepAsync(email), code)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await VerifyAsync(await PasswordStepAsync(email), code)).StatusCode);
    }

    [Fact]
    public async Task Recovery_code_works_once()
    {
        var (email, _, codes) = await UserWithMfaAsync();
        Assert.Equal(10, codes.Count);

        // lower case and without the dash still counts - people type these in by hand
        var typed = codes[0].Replace("-", "").ToLowerInvariant();
        Assert.Equal(HttpStatusCode.OK, (await VerifyAsync(await PasswordStepAsync(email), typed)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await VerifyAsync(await PasswordStepAsync(email), codes[0])).StatusCode);
    }

    [Fact]
    public async Task Wrong_codes_lock_the_account()
    {
        var (email, secret, _) = await UserWithMfaAsync();
        var challenge = await PasswordStepAsync(email);

        for (var i = 0; i < AppUser.MaxFailedLogins; i++)
            await VerifyAsync(challenge, "000000");

        // locked: even a correct code is refused now
        Assert.Equal(HttpStatusCode.Unauthorized, (await VerifyAsync(challenge, CurrentCode(secret, +1))).StatusCode);
    }

    [Fact]
    public async Task Challenge_token_is_not_an_access_token()
    {
        var (email, _, _) = await UserWithMfaAsync();
        var challenge = await PasswordStepAsync(email);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", challenge.ChallengeToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/orders")).StatusCode);
    }

    [Fact]
    public async Task Admin_can_reset_a_lost_2fa()
    {
        var (email, _, _) = await UserWithMfaAsync();
        var admin = await factory.CreateAdminClientAsync();
        var user = (await admin.GetFromJsonAsync<Users>($"/api/users?search={email}"))!.Items.Single();
        Assert.True(user.MfaEnabled);

        (await admin.PostAsync($"/api/users/{user.Id}/reset-mfa", null)).EnsureSuccessStatusCode();

        // password alone is enough again
        var login = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));
        Assert.NotNull((await login.Content.ReadFromJsonAsync<AuthResponse>())!.AccessToken);
    }

    [Fact]
    public async Task Enabling_with_a_wrong_code_keeps_2fa_off()
    {
        var (client, email) = await factory.CreateUserClientAsync();
        await client.PostAsync("/api/auth/mfa/setup", null);

        var enable = await client.PostAsJsonAsync("/api/auth/mfa/enable", new MfaCodeRequest("123456"));

        Assert.Equal(HttpStatusCode.BadRequest, enable.StatusCode);
        Assert.False((await client.GetFromJsonAsync<MeResponse>("/api/auth/me"))!.MfaEnabled);
    }
}
