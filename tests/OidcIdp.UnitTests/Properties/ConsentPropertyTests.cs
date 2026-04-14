using FsCheck;
using FsCheck.Xunit;
using Microsoft.EntityFrameworkCore;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Services;

namespace OidcIdp.UnitTests.Properties;

// Feature: oidc-identity-provider
public class ConsentPropertyTests
{
    private static OidcDbContext CreateInMemoryDb(string dbName)
    {
        var options = new DbContextOptionsBuilder<OidcDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new OidcDbContext(options);
    }

    // Property 21: Consent Enforcement
    // Feature: oidc-identity-provider, Property 21: Consent Enforcement
    // Validates: Requirements 8.1
    [Property(MaxTest = 100)]
    public bool NoExistingConsent_RequiresConsent_ForNonOpenidScopes(NonEmptyString userId, NonEmptyString clientId)
    {
        var dbName = $"ConsentEnforcement_{Guid.NewGuid()}";
        using var db = CreateInMemoryDb(dbName);
        var service = new ConsentService(db);

        // Use a valid GUID for userId
        var userIdGuid = Guid.NewGuid().ToString();

        var result = service.CheckConsentAsync(
            userIdGuid, clientId.Get, new[] { "openid", "profile" })
            .GetAwaiter().GetResult();

        return result.RequiresConsent;
    }

    // Property 22: Consent Persistence (Idempotence)
    // Feature: oidc-identity-provider, Property 22: Consent Persistence
    // Validates: Requirements 8.3
    [Property(MaxTest = 100)]
    public bool SavedConsent_DoesNotRequireConsentAgain(NonEmptyString clientId)
    {
        var dbName = $"ConsentPersistence_{Guid.NewGuid()}";
        using var db = CreateInMemoryDb(dbName);
        var service = new ConsentService(db);

        var userId = Guid.NewGuid().ToString();
        var scopes = new[] { "openid", "profile", "email" };

        service.SaveConsentAsync(userId, clientId.Get, scopes).GetAwaiter().GetResult();

        var result = service.CheckConsentAsync(userId, clientId.Get, scopes)
            .GetAwaiter().GetResult();

        return !result.RequiresConsent;
    }

    // Property 23: Incremental Consent
    // Feature: oidc-identity-provider, Property 23: Incremental Consent
    // Validates: Requirements 8.4
    [Property(MaxTest = 100)]
    public bool IncrementalConsent_OnlyRequiresNewScopes(NonEmptyString clientId)
    {
        var dbName = $"IncrementalConsent_{Guid.NewGuid()}";
        using var db = CreateInMemoryDb(dbName);
        var service = new ConsentService(db);

        var userId = Guid.NewGuid().ToString();
        var initialScopes = new[] { "openid", "profile" };
        var additionalScopes = new[] { "openid", "profile", "email" };

        // Save initial consent
        service.SaveConsentAsync(userId, clientId.Get, initialScopes).GetAwaiter().GetResult();

        // Request additional scopes
        var result = service.CheckConsentAsync(userId, clientId.Get, additionalScopes)
            .GetAwaiter().GetResult();

        // Should only require consent for "email" (new scope)
        return result.RequiresConsent
            && result.ScopesRequiringConsent.Length == 1
            && result.ScopesRequiringConsent[0] == "email";
    }
}
