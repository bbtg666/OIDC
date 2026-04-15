using Microsoft.EntityFrameworkCore;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Services;

namespace OidcIdp.UnitTests;

public class ClientRegistryTests
{
    private static OidcDbContext CreateInMemoryDb(string dbName)
    {
        var options = new DbContextOptionsBuilder<OidcDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new OidcDbContext(options);
    }

    [Fact]
    public async Task RegisterClient_Success_ReturnsClientIdAndSecret()
    {
        using var db = CreateInMemoryDb(nameof(RegisterClient_Success_ReturnsClientIdAndSecret));
        var registry = new ClientRegistry(db);

        var result = await registry.RegisterClientAsync(new ClientRegistrationRequest(
            ClientName: "My App",
            RedirectUris: new[] { "https://myapp.com/callback" },
            ClientType: "confidential"
        ));

        Assert.NotNull(result.ClientId);
        Assert.NotEmpty(result.ClientId);
        Assert.NotNull(result.ClientSecret);
        Assert.True(result.ClientSecret!.Length >= 32);
    }

    [Fact]
    public async Task RegisterClient_MissingRedirectUris_ThrowsArgumentException()
    {
        using var db = CreateInMemoryDb(nameof(RegisterClient_MissingRedirectUris_ThrowsArgumentException));
        var registry = new ClientRegistry(db);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            registry.RegisterClientAsync(new ClientRegistrationRequest(
                ClientName: "My App",
                RedirectUris: Array.Empty<string>()
            )));
    }

    [Fact]
    public async Task RegisterClient_MissingClientName_ThrowsArgumentException()
    {
        using var db = CreateInMemoryDb(nameof(RegisterClient_MissingClientName_ThrowsArgumentException));
        var registry = new ClientRegistry(db);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            registry.RegisterClientAsync(new ClientRegistrationRequest(
                ClientName: "",
                RedirectUris: new[] { "https://myapp.com/callback" }
            )));
    }

    [Fact]
    public void IsRedirectUriAllowed_WithInvalidUri_ReturnsFalse()
    {
        using var db = CreateInMemoryDb(nameof(IsRedirectUriAllowed_WithInvalidUri_ReturnsFalse));
        var registry = new ClientRegistry(db);

        var client = new OidcClient(
            ClientId: "test",
            ClientName: "Test",
            ClientType: "confidential",
            RedirectUris: new[] { "https://registered.example.com/callback" },
            AllowedScopes: new[] { "openid" },
            GrantTypes: new[] { "authorization_code" }
        );

        Assert.False(registry.IsRedirectUriAllowed(client, "https://evil.example.com/callback"));
        Assert.False(registry.IsRedirectUriAllowed(client, "https://registered.example.com/callback/extra"));
        Assert.True(registry.IsRedirectUriAllowed(client, "https://registered.example.com/callback"));
    }

    [Fact]
    public async Task GetClient_ExistingClient_ReturnsClient()
    {
        using var db = CreateInMemoryDb(nameof(GetClient_ExistingClient_ReturnsClient));
        var registry = new ClientRegistry(db);

        var registered = await registry.RegisterClientAsync(new ClientRegistrationRequest(
            ClientName: "My App",
            RedirectUris: new[] { "https://myapp.com/callback" }
        ));

        var client = await registry.GetClientAsync(registered.ClientId);

        Assert.NotNull(client);
        Assert.Equal(registered.ClientId, client!.ClientId);
        Assert.Equal("My App", client.ClientName);
    }

    [Fact]
    public async Task ValidateClientSecret_CorrectSecret_ReturnsTrue()
    {
        using var db = CreateInMemoryDb(nameof(ValidateClientSecret_CorrectSecret_ReturnsTrue));
        var registry = new ClientRegistry(db);

        var registered = await registry.RegisterClientAsync(new ClientRegistrationRequest(
            ClientName: "My App",
            RedirectUris: new[] { "https://myapp.com/callback" },
            ClientType: "confidential"
        ));

        var isValid = await registry.ValidateClientSecretAsync(registered.ClientId, registered.ClientSecret!);
        Assert.True(isValid);
    }

    [Fact]
    public async Task ValidateClientSecret_WrongSecret_ReturnsFalse()
    {
        using var db = CreateInMemoryDb(nameof(ValidateClientSecret_WrongSecret_ReturnsFalse));
        var registry = new ClientRegistry(db);

        var registered = await registry.RegisterClientAsync(new ClientRegistrationRequest(
            ClientName: "My App",
            RedirectUris: new[] { "https://myapp.com/callback" },
            ClientType: "confidential"
        ));

        var isValid = await registry.ValidateClientSecretAsync(registered.ClientId, "wrong-secret");
        Assert.False(isValid);
    }

    [Fact]
    public async Task GetClient_RequireConsentTrue_MapsCorrectly()
    {
        using var db = CreateInMemoryDb(nameof(GetClient_RequireConsentTrue_MapsCorrectly));
        var registry = new ClientRegistry(db);

        // Seed a client with RequireConsent = true directly via DbContext
        db.Clients.Add(new OidcIdp.Infrastructure.Data.Entities.ClientEntity
        {
            ClientId = "third-party-client",
            ClientName = "Third Party App",
            ClientType = "public",
            RedirectUris = new[] { "https://thirdparty.example.com/callback" },
            AllowedScopes = new[] { "openid", "profile" },
            GrantTypes = new[] { "authorization_code" },
            RequireConsent = true,
            IsActive = true
        });
        await db.SaveChangesAsync();

        var client = await registry.GetClientAsync("third-party-client");

        Assert.NotNull(client);
        Assert.True(client!.RequireConsent);
    }

    [Fact]
    public async Task GetClient_RequireConsentFalse_MapsCorrectly()
    {
        using var db = CreateInMemoryDb(nameof(GetClient_RequireConsentFalse_MapsCorrectly));
        var registry = new ClientRegistry(db);

        // Seed a first-party client with RequireConsent = false
        db.Clients.Add(new OidcIdp.Infrastructure.Data.Entities.ClientEntity
        {
            ClientId = "first-party-client",
            ClientName = "Internal Dashboard",
            ClientType = "confidential",
            RedirectUris = new[] { "https://internal.example.com/callback" },
            AllowedScopes = new[] { "openid", "profile", "email", "offline_access" },
            GrantTypes = new[] { "authorization_code", "refresh_token" },
            RequireConsent = false,
            IsActive = true
        });
        await db.SaveChangesAsync();

        var client = await registry.GetClientAsync("first-party-client");

        Assert.NotNull(client);
        Assert.False(client!.RequireConsent);
    }
}
