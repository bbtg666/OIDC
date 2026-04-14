using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OidcIdp.Infrastructure.Data;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace OidcIdp.IntegrationTests;

public class DiscoveryEndpointTests : IAsyncLifetime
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
    public async Task DiscoveryEndpoint_ReturnsHttp200()
    {
        var response = await _client!.GetAsync("/.well-known/openid-configuration");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task DiscoveryEndpoint_ReturnsJsonContentType()
    {
        var response = await _client!.GetAsync("/.well-known/openid-configuration");
        Assert.Contains("application/json", response.Content.Headers.ContentType?.MediaType ?? string.Empty);
    }

    [Fact]
    public async Task DiscoveryEndpoint_ContainsAllRequiredFields()
    {
        var response = await _client!.GetAsync("/.well-known/openid-configuration");
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.True(json.TryGetProperty("issuer", out var issuer) && !string.IsNullOrEmpty(issuer.GetString()));
        Assert.True(json.TryGetProperty("authorization_endpoint", out var authEndpoint) && !string.IsNullOrEmpty(authEndpoint.GetString()));
        Assert.True(json.TryGetProperty("token_endpoint", out var tokenEndpoint) && !string.IsNullOrEmpty(tokenEndpoint.GetString()));
        Assert.True(json.TryGetProperty("jwks_uri", out var jwksUri) && !string.IsNullOrEmpty(jwksUri.GetString()));
        Assert.True(json.TryGetProperty("response_types_supported", out _));
        Assert.True(json.TryGetProperty("subject_types_supported", out _));
        Assert.True(json.TryGetProperty("id_token_signing_alg_values_supported", out _));
    }

    [Fact]
    public async Task DiscoveryEndpoint_ListedEndpoints_AreAccessible()
    {
        var response = await _client!.GetAsync("/.well-known/openid-configuration");
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();

        // JWKS endpoint must be accessible
        var jwksUri = json.GetProperty("jwks_uri").GetString()!;
        var jwksPath = new Uri(jwksUri).PathAndQuery;
        var jwksResponse = await _client.GetAsync(jwksPath);
        Assert.NotEqual(HttpStatusCode.NotFound, jwksResponse.StatusCode);
        Assert.NotEqual(HttpStatusCode.InternalServerError, jwksResponse.StatusCode);
    }
}
