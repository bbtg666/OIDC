using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using Microsoft.EntityFrameworkCore;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Services;

namespace OidcIdp.UnitTests.Properties;

// Feature: oidc-identity-provider
public class ClientPropertyTests
{
    private static OidcDbContext CreateInMemoryDb(string dbName)
    {
        var options = new DbContextOptionsBuilder<OidcDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new OidcDbContext(options);
    }

    // Property 1: Client ID Uniqueness
    // Validates: Requirements 1.1
    [Property(MaxTest = 100)]
    public Property ClientIds_AreUnique_AcrossMultipleRegistrations()
    {
        return Prop.ForAll(
            Arb.From(Gen.Choose(2, 10)),
            n =>
            {
                var dbName = $"ClientIdUniqueness_{Guid.NewGuid()}";
                using var db = CreateInMemoryDb(dbName);
                var registry = new ClientRegistry(db);

                var tasks = Enumerable.Range(0, n).Select(i =>
                    registry.RegisterClientAsync(new ClientRegistrationRequest(
                        ClientName: $"Client {i}",
                        RedirectUris: new[] { $"https://app{i}.example.com/callback" }
                    ))).ToList();

                var results = Task.WhenAll(tasks).GetAwaiter().GetResult();
                var clientIds = results.Select(r => r.ClientId).ToList();

                return clientIds.Distinct().Count() == clientIds.Count;
            });
    }

    // Property 2: Client Secret Length
    // Feature: oidc-identity-provider, Property 2: Client Secret Length
    // Validates: Requirements 1.2
    [Property(MaxTest = 100)]
    public Property ConfidentialClient_SecretLength_AtLeast32Chars(NonEmptyString clientName)
    {
        // Skip whitespace-only names (they're invalid and would throw ArgumentException)
        if (string.IsNullOrWhiteSpace(clientName.Get)) return true.ToProperty();

        var dbName = $"SecretLength_{Guid.NewGuid()}";
        using var db = CreateInMemoryDb(dbName);
        var registry = new ClientRegistry(db);

        var result = registry.RegisterClientAsync(new ClientRegistrationRequest(
            ClientName: clientName.Get,
            RedirectUris: new[] { "https://app.example.com/callback" },
            ClientType: "confidential"
        )).GetAwaiter().GetResult();

        return (result.ClientSecret != null && result.ClientSecret.Length >= 32).ToProperty();
    }

    // Property 3: Redirect URI Whitelist
    // Validates: Requirements 1.3, 9.4
    [Property(MaxTest = 100)]
    public Property UnregisteredRedirectUri_IsNotAllowed(NonEmptyString unregisteredUri)
    {
        var registeredUri = "https://registered.example.com/callback";
        // Skip if the generated URI happens to equal the registered one
        if (unregisteredUri.Get == registeredUri) return true.ToProperty();

        var client = new OidcClient(
            ClientId: "test-client",
            ClientName: "Test",
            ClientType: "confidential",
            RedirectUris: new[] { registeredUri },
            AllowedScopes: new[] { "openid" },
            GrantTypes: new[] { "authorization_code" }
        );

        var dbName = $"RedirectUri_{Guid.NewGuid()}";
        using var db = CreateInMemoryDb(dbName);
        var registry = new ClientRegistry(db);

        return (!registry.IsRedirectUriAllowed(client, unregisteredUri.Get)).ToProperty();
    }

    // Property 4: Required Field Validation
    // Validates: Requirements 1.4
    [Property(MaxTest = 100)]
    public Property Registration_WithMissingRequiredFields_ThrowsException()
    {
        return Prop.ForAll(
            Gen.Elements(
                new ClientRegistrationRequest("", new[] { "https://app.example.com/callback" }),
                new ClientRegistrationRequest("Valid Name", Array.Empty<string>()),
                new ClientRegistrationRequest("Valid Name", null!)
            ).ToArbitrary(),
            invalidRequest =>
            {
                var dbName = $"RequiredFields_{Guid.NewGuid()}";
                using var db = CreateInMemoryDb(dbName);
                var registry = new ClientRegistry(db);

                try
                {
                    registry.RegisterClientAsync(invalidRequest).GetAwaiter().GetResult();
                    return false; // Should have thrown
                }
                catch (ArgumentException)
                {
                    return true; // Expected
                }
            });
    }
}
