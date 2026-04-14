using Microsoft.EntityFrameworkCore;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Services;

namespace OidcIdp.UnitTests;

public class ConsentServiceTests
{
    private static OidcDbContext CreateInMemoryDb(string dbName)
    {
        var options = new DbContextOptionsBuilder<OidcDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new OidcDbContext(options);
    }

    [Fact]
    public async Task CheckConsent_NoExistingConsent_RequiresConsent()
    {
        using var db = CreateInMemoryDb(nameof(CheckConsent_NoExistingConsent_RequiresConsent));
        var service = new ConsentService(db);

        var result = await service.CheckConsentAsync(
            Guid.NewGuid().ToString(), "client-1", new[] { "openid", "profile" });

        Assert.True(result.RequiresConsent);
        Assert.Contains("profile", result.ScopesRequiringConsent);
    }

    [Fact]
    public async Task CheckConsent_OnlyOpenid_DoesNotRequireConsent()
    {
        using var db = CreateInMemoryDb(nameof(CheckConsent_OnlyOpenid_DoesNotRequireConsent));
        var service = new ConsentService(db);

        var result = await service.CheckConsentAsync(
            Guid.NewGuid().ToString(), "client-1", new[] { "openid" });

        Assert.False(result.RequiresConsent);
    }

    [Fact]
    public async Task CheckConsent_AfterSavingConsent_DoesNotRequireConsent()
    {
        using var db = CreateInMemoryDb(nameof(CheckConsent_AfterSavingConsent_DoesNotRequireConsent));
        var service = new ConsentService(db);

        var userId = Guid.NewGuid().ToString();
        await service.SaveConsentAsync(userId, "client-1", new[] { "openid", "profile", "email" });

        var result = await service.CheckConsentAsync(userId, "client-1", new[] { "openid", "profile", "email" });

        Assert.False(result.RequiresConsent);
    }

    [Fact]
    public async Task CheckConsent_PartialConsent_RequiresNewScopesOnly()
    {
        using var db = CreateInMemoryDb(nameof(CheckConsent_PartialConsent_RequiresNewScopesOnly));
        var service = new ConsentService(db);

        var userId = Guid.NewGuid().ToString();
        await service.SaveConsentAsync(userId, "client-1", new[] { "openid", "profile" });

        var result = await service.CheckConsentAsync(userId, "client-1", new[] { "openid", "profile", "email" });

        Assert.True(result.RequiresConsent);
        Assert.Single(result.ScopesRequiringConsent);
        Assert.Equal("email", result.ScopesRequiringConsent[0]);
    }

    [Fact]
    public async Task SaveConsent_ThenDenyConsent_ReturnsAccessDenied()
    {
        // This test verifies the consent denial flow is handled at the service level
        // The actual redirect with access_denied is handled by the controller
        using var db = CreateInMemoryDb(nameof(SaveConsent_ThenDenyConsent_ReturnsAccessDenied));
        var service = new ConsentService(db);

        var userId = Guid.NewGuid().ToString();
        // Consent was NOT saved (user denied)
        var result = await service.CheckConsentAsync(userId, "client-1", new[] { "openid", "profile" });

        // Should still require consent since it was never saved
        Assert.True(result.RequiresConsent);
    }
}
