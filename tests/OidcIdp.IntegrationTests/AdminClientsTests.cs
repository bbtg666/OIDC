using Microsoft.EntityFrameworkCore;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Services;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace OidcIdp.IntegrationTests;

/// <summary>
/// Integration tests for admin client management flows:
/// list clients, update scopes, toggle active.
/// Validates Requirements 12.5, 12.6
/// </summary>
public class AdminClientsTests : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private RedisContainer? _redis;
    private OidcDbContext? _db;
    private StackExchange.Redis.IConnectionMultiplexer? _redisConn;

    private IClientRegistry? _clientRegistry;

    public async Task InitializeAsync()
    {
        _postgres = TestcontainersConfiguration.CreatePostgresBuilder().Build();
        _redis = TestcontainersConfiguration.CreateRedisBuilder().Build();

        await _postgres.StartAsync();
        await _redis.StartAsync();

        var options = new DbContextOptionsBuilder<OidcDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

        _db = new OidcDbContext(options);
        await _db.Database.MigrateAsync();

        // Seed base data (roles, users)
        await DatabaseSeeder.SeedAsync(_db);

        _redisConn = StackExchange.Redis.ConnectionMultiplexer.Connect(_redis.GetConnectionString());
        _clientRegistry = new ClientRegistry(_db);
    }

    public async Task DisposeAsync()
    {
        if (_db != null) await _db.DisposeAsync();
        _redisConn?.Dispose();
        if (_postgres != null) await _postgres.DisposeAsync();
        if (_redis != null) await _redis.DisposeAsync();
    }

    /// <summary>
    /// Requirement 12.5: RegisterClientAsync persists a new client that can be retrieved.
    /// </summary>
    [Fact]
    public async Task RegisterClient_PersistsAndCanBeRetrieved()
    {
        var request = new ClientRegistrationRequest(
            ClientName: "Admin Test Client",
            RedirectUris: new[] { "https://admin-test.example.com/callback" },
            ClientType: "confidential",
            AllowedScopes: new[] { "openid", "profile", "email" }
        );

        var response = await _clientRegistry!.RegisterClientAsync(request);

        Assert.NotNull(response);
        Assert.NotEmpty(response.ClientId);
        Assert.NotNull(response.ClientSecret); // confidential client gets a secret
        Assert.Equal("Admin Test Client", response.ClientName);

        // Retrieve via GetClientAsync
        var client = await _clientRegistry.GetClientAsync(response.ClientId);
        Assert.NotNull(client);
        Assert.Equal("Admin Test Client", client!.ClientName);
        Assert.Equal("confidential", client.ClientType);
        Assert.Contains("openid", client.AllowedScopes);
        Assert.Contains("profile", client.AllowedScopes);
        Assert.Contains("email", client.AllowedScopes);
    }

    /// <summary>
    /// Requirement 12.6: Admin can update allowed_scopes directly via OidcDbContext (as the admin page does).
    /// </summary>
    [Fact]
    public async Task UpdateScopes_ViaDbContext_PersistsChange()
    {
        // Register a client
        var request = new ClientRegistrationRequest(
            ClientName: "Scope Update Client",
            RedirectUris: new[] { "https://scope-test.example.com/callback" },
            ClientType: "public",
            AllowedScopes: new[] { "openid" }
        );

        var response = await _clientRegistry!.RegisterClientAsync(request);

        // Admin updates scopes directly via DbContext (as the Admin/Clients page does)
        var clientEntity = await _db!.Clients
            .FirstOrDefaultAsync(c => c.ClientId == response.ClientId);

        Assert.NotNull(clientEntity);
        clientEntity!.AllowedScopes = new[] { "openid", "profile", "email", "offline_access" };
        await _db.SaveChangesAsync();

        // Verify the change is persisted
        var updatedClient = await _clientRegistry.GetClientAsync(response.ClientId);
        Assert.NotNull(updatedClient);
        Assert.Contains("openid", updatedClient!.AllowedScopes);
        Assert.Contains("profile", updatedClient.AllowedScopes);
        Assert.Contains("email", updatedClient.AllowedScopes);
        Assert.Contains("offline_access", updatedClient.AllowedScopes);
    }

    /// <summary>
    /// Requirement 12.6: Admin can toggle a client's is_active flag via OidcDbContext.
    /// </summary>
    [Fact]
    public async Task ToggleClientActive_ViaDbContext_PersistsChange()
    {
        // Register a client
        var request = new ClientRegistrationRequest(
            ClientName: "Toggle Active Client",
            RedirectUris: new[] { "https://toggle-test.example.com/callback" },
            ClientType: "public",
            AllowedScopes: new[] { "openid" }
        );

        var response = await _clientRegistry!.RegisterClientAsync(request);

        // Verify client is active initially
        var clientBefore = await _clientRegistry.GetClientAsync(response.ClientId);
        Assert.NotNull(clientBefore);

        // Admin deactivates the client via DbContext
        var clientEntity = await _db!.Clients
            .FirstOrDefaultAsync(c => c.ClientId == response.ClientId);

        Assert.NotNull(clientEntity);
        Assert.True(clientEntity!.IsActive);

        clientEntity.IsActive = false;
        await _db.SaveChangesAsync();

        // GetClientAsync filters by IsActive=true, so deactivated client should not be found
        var clientAfterDeactivate = await _clientRegistry.GetClientAsync(response.ClientId);
        Assert.Null(clientAfterDeactivate);

        // Re-activate
        clientEntity.IsActive = true;
        await _db.SaveChangesAsync();

        var clientAfterReactivate = await _clientRegistry.GetClientAsync(response.ClientId);
        Assert.NotNull(clientAfterReactivate);
    }

    /// <summary>
    /// Requirement 12.5: Seeded clients from DatabaseSeeder are visible in the DB.
    /// </summary>
    [Fact]
    public async Task SeededClients_AreVisibleInDatabase()
    {
        var clients = await _db!.Clients.ToListAsync();

        Assert.True(clients.Count >= 2, "Should have at least 2 seeded clients");

        var confidential = clients.FirstOrDefault(c => c.ClientId == "confidential-client");
        var publicSpa = clients.FirstOrDefault(c => c.ClientId == "public-spa-client");

        Assert.NotNull(confidential);
        Assert.NotNull(publicSpa);

        Assert.Equal("confidential", confidential!.ClientType);
        Assert.Equal("public", publicSpa!.ClientType);
        Assert.True(confidential.IsActive);
        Assert.True(publicSpa.IsActive);
    }

    /// <summary>
    /// Requirement 12.6: Admin can update redirect_uris directly via OidcDbContext.
    /// </summary>
    [Fact]
    public async Task UpdateRedirectUris_ViaDbContext_PersistsChange()
    {
        // Register a client
        var request = new ClientRegistrationRequest(
            ClientName: "Redirect URI Update Client",
            RedirectUris: new[] { "https://original.example.com/callback" },
            ClientType: "confidential",
            AllowedScopes: new[] { "openid" }
        );

        var response = await _clientRegistry!.RegisterClientAsync(request);

        // Admin updates redirect URIs via DbContext
        var clientEntity = await _db!.Clients
            .FirstOrDefaultAsync(c => c.ClientId == response.ClientId);

        Assert.NotNull(clientEntity);
        clientEntity!.RedirectUris = new[]
        {
            "https://original.example.com/callback",
            "https://new.example.com/callback"
        };
        await _db.SaveChangesAsync();

        // Verify via OidcClient model
        var updatedClient = await _clientRegistry.GetClientAsync(response.ClientId);
        Assert.NotNull(updatedClient);
        Assert.Contains("https://original.example.com/callback", updatedClient!.RedirectUris);
        Assert.Contains("https://new.example.com/callback", updatedClient.RedirectUris);
    }
}
