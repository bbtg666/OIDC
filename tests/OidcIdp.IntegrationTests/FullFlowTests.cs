using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;
using Microsoft.IdentityModel.Tokens;

namespace OidcIdp.IntegrationTests;

public class FullFlowTests : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private RedisContainer? _redis;
    private WebApplicationFactory<Program>? _factory;
    private HttpClient? _client;

    public async Task InitializeAsync()
    {
        _postgres = TestcontainersConfiguration.CreatePostgresBuilder().Build();
        _redis = TestcontainersConfiguration.CreateRedisBuilder().Build();

        await _postgres.StartAsync();
        await _redis.StartAsync();

        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    // Remove existing DbContext registration
                    var dbDescriptor = services.SingleOrDefault(d =>
                        d.ServiceType == typeof(DbContextOptions<OidcDbContext>));
                    if (dbDescriptor != null) services.Remove(dbDescriptor);

                    // Add test DbContext
                    services.AddDbContext<OidcDbContext>(options =>
                        options.UseNpgsql(_postgres!.GetConnectionString()));

                    // Override Redis connection
                    var redisDescriptor = services.SingleOrDefault(d =>
                        d.ServiceType == typeof(StackExchange.Redis.IConnectionMultiplexer));
                    if (redisDescriptor != null) services.Remove(redisDescriptor);

                    services.AddSingleton<StackExchange.Redis.IConnectionMultiplexer>(_ =>
                        StackExchange.Redis.ConnectionMultiplexer.Connect(_redis!.GetConnectionString()));
                });

                builder.UseSetting("Jwt:Issuer", "https://localhost");
            });

        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        // Run migrations and seed test data
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OidcDbContext>();
        await db.Database.MigrateAsync();
        await DatabaseSeeder.SeedAsync(db);
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        if (_factory != null) await _factory.DisposeAsync();
        if (_postgres != null) await _postgres.DisposeAsync();
        if (_redis != null) await _redis.DisposeAsync();
    }

    private static string ComputeCodeChallenge(string verifier)
    {
        var bytes = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    [Fact]
    public async Task AuthorizationCodeFlow_WithPkce_ReturnsValidTokens()
    {
        // 1. Register client
        var registerRequest = new ClientRegistrationRequest(
            ClientName: "Integration Test Client",
            RedirectUris: new[] { "https://app.example.com/callback" },
            ClientType: "public",
            AllowedScopes: new[] { "openid", "profile", "email" }
        );

        var registerResponse = await _client!.PostAsJsonAsync("/oauth2/register", registerRequest);
        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);

        var clientData = await registerResponse.Content.ReadFromJsonAsync<JsonElement>();
        var clientId = clientData.GetProperty("clientId").GetString()!;

        // 2. Generate PKCE pair
        var codeVerifier = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var codeChallenge = ComputeCodeChallenge(codeVerifier);

        // 3. Login (POST to /oauth2/authorize/login) — use test seed credentials
        var loginForm = new FormUrlEncodedContent(new[]
        {
            new KeyValuePair<string, string>("username", TestCredentials.AdminUsername),
            new KeyValuePair<string, string>("password", TestCredentials.UserPassword),
            new KeyValuePair<string, string>("client_id", clientId),
            new KeyValuePair<string, string>("redirect_uri", "https://app.example.com/callback"),
            new KeyValuePair<string, string>("scope", "openid profile email"),
            new KeyValuePair<string, string>("state", "test-state-123"),
            new KeyValuePair<string, string>("code_challenge", codeChallenge),
            new KeyValuePair<string, string>("code_challenge_method", "S256")
        });

        var loginResponse = await _client.PostAsync("/oauth2/authorize/login", loginForm);

        // Login should redirect with code
        Assert.Equal(HttpStatusCode.Redirect, loginResponse.StatusCode);
        var location = loginResponse.Headers.Location!.ToString();
        Assert.Contains("code=", location);
        Assert.Contains("state=test-state-123", location);

        // Extract code from redirect URL
        var uri = new Uri(location);
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query);
        var code = query["code"].FirstOrDefault() ?? throw new InvalidOperationException("No code in redirect");

        // 4. Exchange code for tokens
        var tokenForm = new FormUrlEncodedContent(new[]
        {
            new KeyValuePair<string, string>("grant_type", "authorization_code"),
            new KeyValuePair<string, string>("code", code),
            new KeyValuePair<string, string>("code_verifier", codeVerifier),
            new KeyValuePair<string, string>("redirect_uri", "https://app.example.com/callback"),
            new KeyValuePair<string, string>("client_id", clientId)
        });

        var tokenResponse = await _client.PostAsync("/oauth2/token", tokenForm);
        Assert.Equal(HttpStatusCode.OK, tokenResponse.StatusCode);

        var tokenData = await tokenResponse.Content.ReadFromJsonAsync<JsonElement>();
        var accessToken = tokenData.GetProperty("access_token").GetString()!;
        var idToken = tokenData.GetProperty("id_token").GetString()!;

        Assert.NotEmpty(accessToken);
        Assert.NotEmpty(idToken);

        // 5. Verify ID Token with JWKS
        var jwksResponse = await _client.GetAsync("/.well-known/jwks.json");
        Assert.Equal(HttpStatusCode.OK, jwksResponse.StatusCode);

        var jwksJson = await jwksResponse.Content.ReadAsStringAsync();
        var jwks = new JsonWebKeySet(jwksJson);

        var handler = new JwtSecurityTokenHandler();
        handler.InboundClaimTypeMap.Clear();
        var validationParams = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = "https://localhost",
            ValidateAudience = false,
            ValidateLifetime = true,
            IssuerSigningKeys = jwks.Keys,
            ClockSkew = TimeSpan.Zero
        };

        var principal = handler.ValidateToken(idToken, validationParams, out _);
        Assert.NotNull(principal.FindFirst("sub")?.Value);

        // 6. Call UserInfo endpoint
        _client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

        var userInfoResponse = await _client.GetAsync("/oauth2/userinfo");
        Assert.Equal(HttpStatusCode.OK, userInfoResponse.StatusCode);

        var userInfo = await userInfoResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(userInfo.TryGetProperty("sub", out _));

        _client.DefaultRequestHeaders.Authorization = null;
    }
}
