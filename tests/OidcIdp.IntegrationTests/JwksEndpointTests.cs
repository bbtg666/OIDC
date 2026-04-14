using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace OidcIdp.IntegrationTests;

public class JwksEndpointTests : IAsyncLifetime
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
                    var dbDescriptor = services.SingleOrDefault(d =>
                        d.ServiceType == typeof(DbContextOptions<OidcDbContext>));
                    if (dbDescriptor != null) services.Remove(dbDescriptor);
                    services.AddDbContext<OidcDbContext>(options =>
                        options.UseNpgsql(_postgres!.GetConnectionString()));

                    var redisDescriptor = services.SingleOrDefault(d =>
                        d.ServiceType == typeof(StackExchange.Redis.IConnectionMultiplexer));
                    if (redisDescriptor != null) services.Remove(redisDescriptor);
                    services.AddSingleton<StackExchange.Redis.IConnectionMultiplexer>(_ =>
                        StackExchange.Redis.ConnectionMultiplexer.Connect(_redis!.GetConnectionString()));
                });
                builder.UseSetting("Jwt:Issuer", "https://localhost");
            });

        _client = _factory.CreateClient();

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

    [Fact]
    public async Task JwksEndpoint_ReturnsHttp200()
    {
        var response = await _client!.GetAsync("/.well-known/jwks.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task JwksEndpoint_ReturnsValidJwksFormat()
    {
        var response = await _client!.GetAsync("/.well-known/jwks.json");
        var json = await response.Content.ReadAsStringAsync();

        var jwks = new JsonWebKeySet(json);
        Assert.NotEmpty(jwks.Keys);

        var key = jwks.Keys.First();
        Assert.Equal("RSA", key.Kty);
        Assert.Equal("sig", key.Use);
        Assert.NotEmpty(key.N); // modulus
        Assert.NotEmpty(key.E); // exponent
    }

    [Fact]
    public async Task JwksEndpoint_PublicKey_CanVerifyIssuedToken()
    {
        // Register a client and issue a token
        var registerRequest = new ClientRegistrationRequest(
            ClientName: "JWKS Test Client",
            RedirectUris: new[] { "https://app.example.com/callback" },
            ClientType: "public"
        );

        var registerResponse = await _client!.PostAsJsonAsync("/oauth2/register", registerRequest);
        var clientData = await registerResponse.Content.ReadFromJsonAsync<JsonElement>();
        var clientId = clientData.GetProperty("clientId").GetString()!;

        // Login to get a token — use test seed credentials
        var loginForm = new FormUrlEncodedContent(new[]
        {
            new KeyValuePair<string, string>("username", TestCredentials.AdminUsername),
            new KeyValuePair<string, string>("password", TestCredentials.UserPassword),
            new KeyValuePair<string, string>("client_id", clientId),
            new KeyValuePair<string, string>("redirect_uri", "https://app.example.com/callback"),
            new KeyValuePair<string, string>("scope", "openid"),
            new KeyValuePair<string, string>("state", "state")
        });

        var loginClient = _factory!.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var loginResponse = await loginClient.PostAsync("/oauth2/authorize/login", loginForm);
        var location = loginResponse.Headers.Location!.ToString();

        var uri = new Uri(location);
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query);
        var code = query["code"].FirstOrDefault() ?? throw new InvalidOperationException("No code in redirect");

        var tokenForm = new FormUrlEncodedContent(new[]
        {
            new KeyValuePair<string, string>("grant_type", "authorization_code"),
            new KeyValuePair<string, string>("code", code),
            new KeyValuePair<string, string>("redirect_uri", "https://app.example.com/callback"),
            new KeyValuePair<string, string>("client_id", clientId)
        });

        var tokenResponse = await _client.PostAsync("/oauth2/token", tokenForm);
        var tokenData = await tokenResponse.Content.ReadFromJsonAsync<JsonElement>();
        var idToken = tokenData.GetProperty("id_token").GetString()!;

        // Get JWKS and verify token
        var jwksResponse = await _client.GetAsync("/.well-known/jwks.json");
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

        loginClient.Dispose();
    }
}
