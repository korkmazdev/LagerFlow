using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using LagerFlow.Application.Auth;
using LagerFlow.Application.Products;
using LagerFlow.Application.Users;
using LagerFlow.Domain.Users;
using Microsoft.AspNetCore.Mvc.Testing;

namespace LagerFlow.IntegrationTests;

/// <summary>
/// Refresh tokens, sessions, roles and the security log.
/// The cookie is marked Secure and the test server runs on http, so the cookie jar
/// would silently drop it - these tests pass the cookie by hand instead.
/// </summary>
[Collection(nameof(ApiCollection))]
public class AuthSessionTests(ApiFactory factory)
{
    private const string Password = "a-long-enough-password";

    private sealed record Session(AuthResponse Auth, string Cookie);

    private HttpClient Raw() => factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    private static string ReadCookie(HttpResponseMessage response)
    {
        var header = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("lf_refresh="));
        return header.Split(';')[0]; // "lf_refresh=<token>"
    }

    private async Task<Session> LoginAsync(string email, string password = Password)
    {
        var response = await Raw().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        response.EnsureSuccessStatusCode();
        return new((await response.Content.ReadFromJsonAsync<AuthResponse>())!, ReadCookie(response));
    }

    private async Task<string> RegisterAsync()
    {
        var email = $"s-{Guid.NewGuid():N}@test.local";
        (await Raw().PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, Password))).EnsureSuccessStatusCode();
        return email;
    }

    private Task<HttpResponseMessage> RefreshAsync(string cookie, bool withHeader = true)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        request.Headers.Add("Cookie", cookie);
        if (withHeader) request.Headers.Add("X-LagerFlow-Client", "1");
        return Raw().SendAsync(request);
    }

    private HttpClient Bearer(AuthResponse auth)
    {
        var client = Raw();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return client;
    }

    private async Task<Guid> UserIdAsync(string email)
    {
        var admin = await factory.CreateAdminClientAsync();
        var page = await admin.GetFromJsonAsync<PagedResultDto>($"/api/users?search={email}");
        return page!.Items.Single().Id;
    }

    private sealed record PagedResultDto(List<UserDto> Items);

    [Fact]
    public async Task Refresh_rotates_the_token()
    {
        var session = await LoginAsync(await RegisterAsync());

        var response = await RefreshAsync(session.Cookie);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEqual(session.Cookie, ReadCookie(response));
        // the old token is spent
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(session.Cookie)).StatusCode);
    }

    [Fact]
    public async Task Reusing_a_rotated_token_revokes_the_whole_family()
    {
        var session = await LoginAsync(await RegisterAsync());
        var rotated = ReadCookie(await RefreshAsync(session.Cookie));

        // attacker replays the stolen, already-rotated token...
        await RefreshAsync(session.Cookie);

        // ...so the legitimate newer token stops working too
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(rotated)).StatusCode);
    }

    [Fact]
    public async Task Refresh_without_client_header_is_forbidden()
    {
        var session = await LoginAsync(await RegisterAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await RefreshAsync(session.Cookie, withHeader: false)).StatusCode);
    }

    [Fact]
    public async Task Logout_kills_the_refresh_token()
    {
        var session = await LoginAsync(await RegisterAsync());
        var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logout.Headers.Add("Cookie", session.Cookie);
        logout.Headers.Add("X-LagerFlow-Client", "1");

        Assert.Equal(HttpStatusCode.NoContent, (await Raw().SendAsync(logout)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(session.Cookie)).StatusCode);
    }

    [Fact]
    public async Task Change_password_revokes_other_sessions()
    {
        var email = await RegisterAsync();
        var laptop = await LoginAsync(email);
        var phone = await LoginAsync(email);

        var response = await Bearer(laptop.Auth).PostAsJsonAsync("/api/auth/change-password",
            new ChangePasswordRequest(Password, "a-brand-new-password-42"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(phone.Cookie)).StatusCode);
        await LoginAsync(email, "a-brand-new-password-42");
    }

    [Fact]
    public async Task Account_locks_after_repeated_failed_logins()
    {
        var email = await RegisterAsync();
        for (var i = 0; i < AppUser.MaxFailedLogins; i++)
            await Raw().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "wrong-password-xx"));

        // even the right password is refused while locked
        var response = await Raw().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Disabling_a_user_blocks_login_and_refresh()
    {
        var email = await RegisterAsync();
        var session = await LoginAsync(email);
        var admin = await factory.CreateAdminClientAsync();

        (await admin.PostAsync($"/api/users/{await UserIdAsync(email)}/disable", null)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(session.Cookie)).StatusCode);
        var login = await Raw().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Admin_cannot_demote_or_disable_themselves()
    {
        var admin = await factory.CreateAdminClientAsync();
        var me = await admin.GetFromJsonAsync<MeResponse>("/api/auth/me");

        var demote = await admin.PutAsJsonAsync($"/api/users/{me!.Id}/role", new ChangeRoleRequest(Roles.User));
        var disable = await admin.PostAsync($"/api/users/{me.Id}/disable", null);

        Assert.Equal(HttpStatusCode.BadRequest, demote.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, disable.StatusCode);
    }

    [Fact]
    public async Task Warehouse_role_gets_exactly_its_permissions()
    {
        var email = await RegisterAsync();
        var admin = await factory.CreateAdminClientAsync();
        (await admin.PutAsJsonAsync($"/api/users/{await UserIdAsync(email)}/role",
            new ChangeRoleRequest(Roles.Warehouse))).EnsureSuccessStatusCode();

        // the role is in the token, so sign in again to pick it up
        var session = await LoginAsync(email);
        Assert.Equal(Roles.Warehouse, session.Auth.Role);
        var client = Bearer(session.Auth);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/products",
            new CreateProductRequest($"WH-{Guid.NewGuid():N}"[..12], "Nope", 1, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/security-events")).StatusCode);
    }

    [Fact]
    public async Task Role_change_revokes_existing_sessions()
    {
        var email = await RegisterAsync();
        var session = await LoginAsync(email);
        var admin = await factory.CreateAdminClientAsync();

        (await admin.PutAsJsonAsync($"/api/users/{await UserIdAsync(email)}/role",
            new ChangeRoleRequest(Roles.Warehouse))).EnsureSuccessStatusCode();

        // otherwise the old refresh token would keep minting tokens with the old role
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(session.Cookie)).StatusCode);
    }

    [Fact]
    public async Task Failed_logins_show_up_in_the_security_log()
    {
        var email = await RegisterAsync();
        await Raw().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "wrong-password-xx"));

        var admin = await factory.CreateAdminClientAsync();
        var events = await admin.GetFromJsonAsync<List<SecurityEventDto>>(
            $"/api/security-events?type=LoginFailed&email={email}");

        Assert.Single(events!);
    }

    [Fact]
    public async Task Normal_user_cannot_read_the_security_log()
    {
        var (client, _) = await factory.CreateUserClientAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/security-events")).StatusCode);
    }
}
