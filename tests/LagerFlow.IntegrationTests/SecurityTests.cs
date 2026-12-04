using System.Net;
using System.Net.Http.Json;
using LagerFlow.Application.Auth;
using LagerFlow.Application.Products;

namespace LagerFlow.IntegrationTests;

[Collection(nameof(ApiCollection))]
public class SecurityTests(ApiFactory factory)
{
    [Theory]
    [InlineData("/api/orders")]
    [InlineData("/odata/Products")]
    public async Task Endpoints_require_a_token_by_default(string url)
    {
        var response = await factory.CreateClient().GetAsync(url);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Health_endpoint_is_public()
    {
        var response = await factory.CreateClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/odata/Products")]
    [InlineData("/api/products/00000000-0000-0000-0000-000000000001")]
    public async Task Customers_cannot_read_internal_product_data(string url)
    {
        var (client, _) = await factory.CreateUserClientAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Shop_catalogue_hides_locations_and_exact_stock()
    {
        var (client, _) = await factory.CreateUserClientAsync();

        var json = await client.GetStringAsync("/api/shop/products");

        Assert.Contains("\"inStock\"", json);
        Assert.DoesNotContain("location", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("reorderPoint", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("stockQuantity", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Normal_user_cannot_create_products()
    {
        var (client, _) = await factory.CreateUserClientAsync();

        var response = await client.PostAsJsonAsync("/api/products",
            new CreateProductRequest("HACK-1", "Free stuff", 0, 9999));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Tampered_token_is_rejected()
    {
        var (client, _) = await factory.CreateUserClientAsync();
        var token = client.DefaultRequestHeaders.Authorization!.Parameter!;

        // flip a character in the signature part
        var tampered = token[..^2] + (token[^2] == 'a' ? 'b' : 'a') + token[^1];
        client.DefaultRequestHeaders.Authorization = new("Bearer", tampered);

        var response = await client.GetAsync("/api/orders");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_gives_same_error_for_unknown_user_and_wrong_password()
    {
        var client = factory.CreateClient();

        var unknown = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest("nobody@test.local", "whatever-password"));
        var wrongPassword = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest(ApiFactory.AdminEmail, "wrong-password-123"));

        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(await Detail(unknown), await Detail(wrongPassword));
    }

    [Fact]
    public async Task Account_is_locked_after_five_failed_logins()
    {
        var (_, email) = await factory.CreateUserClientAsync();
        var client = factory.CreateClient();

        for (var i = 0; i < 5; i++)
            await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "wrong-password-123"));

        // even the correct password is refused while locked
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "a-long-enough-password"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("locked", await Detail(response));
    }

    [Fact]
    public async Task Register_rejects_short_passwords()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/register",
            new RegisterRequest($"{Guid.NewGuid():N}@test.local", "short"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Responses_include_security_headers_and_no_server_header()
    {
        var response = await factory.CreateClient().GetAsync("/health");

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.False(response.Headers.Contains("Server"));
    }

    [Fact]
    public async Task Errors_do_not_leak_internal_details()
    {
        var client = await factory.CreateAdminClientAsync();
        var response = await client.GetAsync($"/api/products/{Guid.NewGuid()}");

        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("   at ", body); // no stack trace
        Assert.Contains("traceId", body);
    }

    private static async Task<string> Detail(HttpResponseMessage r) =>
        (await r.Content.ReadFromJsonAsync<Dictionary<string, object>>())!["detail"].ToString()!;
}
