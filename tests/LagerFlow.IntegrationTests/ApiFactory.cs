using System.Net.Http.Headers;
using System.Net.Http.Json;
using LagerFlow.Application.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.MsSql;

namespace LagerFlow.IntegrationTests;

/// <summary>
/// Spins up a real SQL Server in Docker (Testcontainers) and runs the API
/// against it. Slower than an in-memory db, but EF's in-memory provider
/// doesn't support rowversion, check constraints or unique filtered indexes -
/// exactly the things I want to test.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminEmail = "admin@test.local";
    public const string AdminPassword = "Admin_Test_Passw0rd!";

    private readonly MsSqlContainer _db = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Development -> runs migrations + seed on startup
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", _db.GetConnectionString());
        builder.UseSetting("Jwt:SigningKey", "integration-test-signing-key-0123456789");
        builder.UseSetting("Mfa:EncryptionKey", Convert.ToBase64String(new byte[32]));
        builder.UseSetting("Seed:AdminEmail", AdminEmail);
        builder.UseSetting("Seed:AdminPassword", AdminPassword);
        builder.UseSetting("RateLimiting:AuthPermitLimit", "1000");
    }

    public async Task<HttpClient> CreateClientAsAsync(string email, string password)
    {
        var client = CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        login.EnsureSuccessStatusCode();
        var auth = await login.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return client;
    }

    public Task<HttpClient> CreateAdminClientAsync() => CreateClientAsAsync(AdminEmail, AdminPassword);

    /// <summary>Registers a fresh user (unique email per call) and returns a logged in client.</summary>
    public async Task<(HttpClient Client, string Email)> CreateUserClientAsync()
    {
        var email = $"user-{Guid.NewGuid():N}@test.local";
        const string password = "a-long-enough-password";
        var anon = CreateClient();
        (await anon.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, password))).EnsureSuccessStatusCode();
        return (await CreateClientAsAsync(email, password), email);
    }

    public Task InitializeAsync() => _db.StartAsync();

    public new Task DisposeAsync() => _db.DisposeAsync().AsTask();
}

[CollectionDefinition(nameof(ApiCollection))]
public class ApiCollection : ICollectionFixture<ApiFactory>;
