using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace OidcIdp.IntegrationTests;

public class ClientRegistrationApiTests : IAsyncLifetime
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
    public async Task RegisterClient_ValidRequest_Returns201WithClientId()
    {
        var request = new ClientRegistrationRequest(
            ClientName: "My Test App",
            RedirectUris: new[] { "https://myapp.com/callback" },
            ClientType: "confidential"
        );

        var response = await _client!.PostAsJsonAsync("/oauth2/register", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var data = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(data.TryGetProperty("clientId", out var clientId));
        Assert.NotEmpty(clientId.GetString()!);
        Assert.True(data.TryGetProperty("clientSecret", out var secret));
        Assert.NotEmpty(secret.GetString()!);
    }

    [Fact]
    public async Task RegisterClient_MissingClientName_Returns400()
    {
        var request = new { redirect_uris = new[] { "https://myapp.com/callback" } };

        var response = await _client!.PostAsJsonAsync("/oauth2/register", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task RegisterClient_MissingRedirectUris_Returns400()
    {
        // Send a request with empty redirect_uris
        var request = new ClientRegistrationRequest(
            ClientName: "My App",
            RedirectUris: Array.Empty<string>()
        );

        var response = await _client!.PostAsJsonAsync("/oauth2/register", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var data = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("invalid_client_metadata", data.GetProperty("error").GetString());
    }

    [Fact]
    public async Task RegisterClient_TwoClients_HaveDifferentClientIds()
    {
        var request1 = new ClientRegistrationRequest(
            ClientName: "App One",
            RedirectUris: new[] { "https://app1.com/callback" }
        );
        var request2 = new ClientRegistrationRequest(
            ClientName: "App Two",
            RedirectUris: new[] { "https://app2.com/callback" }
        );

        var response1 = await _client!.PostAsJsonAsync("/oauth2/register", request1);
        var response2 = await _client!.PostAsJsonAsync("/oauth2/register", request2);

        var data1 = await response1.Content.ReadFromJsonAsync<JsonElement>();
        var data2 = await response2.Content.ReadFromJsonAsync<JsonElement>();

        var clientId1 = data1.GetProperty("clientId").GetString();
        var clientId2 = data2.GetProperty("clientId").GetString();

        Assert.NotEqual(clientId1, clientId2);
    }
}
