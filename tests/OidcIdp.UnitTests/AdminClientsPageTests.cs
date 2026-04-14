using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Moq;
using OidcIdp.Api.Pages.Admin;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Data.Entities;

namespace OidcIdp.UnitTests;

/// <summary>
/// Unit tests for ClientsModel (Admin Clients page).
/// Requirements: 12.5, 12.6, 12.7
/// </summary>
public class AdminClientsPageTests
{
    private const string SessionCookieName = "oidc_session";
    private const string FakeSessionId = "admin-session-id";
    private static readonly Guid AdminUserId = Guid.NewGuid();

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static OidcDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<OidcDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new OidcDbContext(options);
    }

    private static Session MakeAdminSession() => new Session(
        SessionId: FakeSessionId,
        UserId: AdminUserId.ToString(),
        ClientId: "direct-login",
        Scopes: new[] { "openid", "profile" },
        CreatedAt: DateTimeOffset.UtcNow,
        ExpiresAt: DateTimeOffset.UtcNow.AddHours(8)
    );

    private static ClientEntity MakeClientEntity(string clientId = "test-client") => new ClientEntity
    {
        Id = Guid.NewGuid(),
        ClientId = clientId,
        ClientName = "Test Client",
        ClientType = "confidential",
        AllowedScopes = new[] { "openid", "profile" },
        RedirectUris = new[] { "https://app.example.com/callback" },
        IsActive = true
    };

    /// <summary>
    /// Creates a ClientsModel with mocked services, an in-memory DB, and optional session cookie.
    /// </summary>
    private static (ClientsModel model, Mock<ISessionService> sessionMock, Mock<IUserService> userMock, OidcDbContext db)
        CreateModel(string? cookieValue = FakeSessionId)
    {
        var sessionMock = new Mock<ISessionService>();
        var userMock = new Mock<IUserService>();
        var db = CreateContext();

        var model = new ClientsModel(sessionMock.Object, userMock.Object, db);

        var httpContext = new DefaultHttpContext();
        if (cookieValue != null)
        {
            httpContext.Request.Headers["Cookie"] = $"{SessionCookieName}={cookieValue}";
        }

        model.PageContext = new PageContext
        {
            HttpContext = httpContext
        };

        return (model, sessionMock, userMock, db);
    }

    /// <summary>
    /// Sets up mocks so the session resolves to an admin user.
    /// </summary>
    private static void SetupAdminSession(Mock<ISessionService> sessionMock, Mock<IUserService> userMock)
    {
        sessionMock
            .Setup(s => s.GetActiveSessionAsync(FakeSessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeAdminSession());
        userMock
            .Setup(u => u.HasRoleAsync(AdminUserId, "admin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
    }

    // ── GET ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task OnGet_NoSession_RedirectsToProfile()
    {
        var (model, _, _, _) = CreateModel(cookieValue: null);

        var result = await model.OnGetAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Profile", redirect.Url);
    }

    [Fact]
    public async Task OnGet_NotAdmin_RedirectsToProfile()
    {
        var (model, sessionMock, userMock, _) = CreateModel();

        sessionMock
            .Setup(s => s.GetActiveSessionAsync(FakeSessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeAdminSession());
        userMock
            .Setup(u => u.HasRoleAsync(AdminUserId, "admin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false); // not admin

        var result = await model.OnGetAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Profile", redirect.Url);
    }

    [Fact]
    public async Task OnGet_AdminUser_LoadsClients()
    {
        var (model, sessionMock, userMock, db) = CreateModel();
        SetupAdminSession(sessionMock, userMock);

        var client1 = MakeClientEntity("client-a");
        client1.ClientName = "Alpha App";
        var client2 = MakeClientEntity("client-b");
        client2.ClientName = "Beta App";
        db.Clients.AddRange(client1, client2);
        await db.SaveChangesAsync();

        var result = await model.OnGetAsync();

        Assert.IsType<PageResult>(result);
        Assert.Equal(2, model.Clients.Count);
    }

    // ── POST — ToggleActive ───────────────────────────────────────────────────

    [Fact]
    public async Task OnPostToggleActive_AdminUser_UpdatesClient()
    {
        var (model, sessionMock, userMock, db) = CreateModel();
        SetupAdminSession(sessionMock, userMock);

        var client = MakeClientEntity();
        client.IsActive = true;
        db.Clients.Add(client);
        await db.SaveChangesAsync();

        var result = await model.OnPostToggleActiveAsync(client.Id, isActive: false);

        Assert.IsType<RedirectToPageResult>(result);
        var updated = await db.Clients.FindAsync(client.Id);
        Assert.NotNull(updated);
        Assert.False(updated!.IsActive);
    }

    [Fact]
    public async Task OnPostToggleActive_NoSession_RedirectsToProfile()
    {
        var (model, _, _, _) = CreateModel(cookieValue: null);

        var result = await model.OnPostToggleActiveAsync(Guid.NewGuid(), isActive: false);

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Profile", redirect.Url);
    }

    // ── POST — UpdateScopes ───────────────────────────────────────────────────

    [Fact]
    public async Task OnPostUpdateScopes_AdminUser_UpdatesClient()
    {
        var (model, sessionMock, userMock, db) = CreateModel();
        SetupAdminSession(sessionMock, userMock);

        var client = MakeClientEntity();
        client.AllowedScopes = new[] { "openid" };
        db.Clients.Add(client);
        await db.SaveChangesAsync();

        var result = await model.OnPostUpdateScopesAsync(client.Id, "openid, profile, email");

        Assert.IsType<RedirectToPageResult>(result);
        var updated = await db.Clients.FindAsync(client.Id);
        Assert.NotNull(updated);
        Assert.Equal(new[] { "openid", "profile", "email" }, updated!.AllowedScopes);
    }

    [Fact]
    public async Task OnPostUpdateScopes_NoSession_RedirectsToProfile()
    {
        var (model, _, _, _) = CreateModel(cookieValue: null);

        var result = await model.OnPostUpdateScopesAsync(Guid.NewGuid(), "openid");

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Profile", redirect.Url);
    }

    // ── POST — UpdateRedirectUris ─────────────────────────────────────────────

    [Fact]
    public async Task OnPostUpdateRedirectUris_AdminUser_UpdatesClient()
    {
        var (model, sessionMock, userMock, db) = CreateModel();
        SetupAdminSession(sessionMock, userMock);

        var client = MakeClientEntity();
        client.RedirectUris = new[] { "https://old.example.com/callback" };
        db.Clients.Add(client);
        await db.SaveChangesAsync();

        var newUris = "https://app.example.com/callback\nhttps://app.example.com/silent";
        var result = await model.OnPostUpdateRedirectUrisAsync(client.Id, newUris);

        Assert.IsType<RedirectToPageResult>(result);
        var updated = await db.Clients.FindAsync(client.Id);
        Assert.NotNull(updated);
        Assert.Equal(
            new[] { "https://app.example.com/callback", "https://app.example.com/silent" },
            updated!.RedirectUris);
    }

    [Fact]
    public async Task OnPostUpdateRedirectUris_NoSession_RedirectsToProfile()
    {
        var (model, _, _, _) = CreateModel(cookieValue: null);

        var result = await model.OnPostUpdateRedirectUrisAsync(Guid.NewGuid(), "https://example.com/cb");

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Profile", redirect.Url);
    }

    // ── POST — Delete ─────────────────────────────────────────────────────────

    [Fact]
    public async Task OnPostDelete_AdminUser_DeletesClient()
    {
        var (model, sessionMock, userMock, db) = CreateModel();
        SetupAdminSession(sessionMock, userMock);

        var client = MakeClientEntity();
        db.Clients.Add(client);
        await db.SaveChangesAsync();

        var result = await model.OnPostDeleteAsync(client.Id);

        Assert.IsType<RedirectToPageResult>(result);
        var deleted = await db.Clients.FindAsync(client.Id);
        Assert.Null(deleted);
    }

    [Fact]
    public async Task OnPostDelete_NoSession_RedirectsToProfile()
    {
        var (model, _, _, _) = CreateModel(cookieValue: null);

        var result = await model.OnPostDeleteAsync(Guid.NewGuid());

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Profile", redirect.Url);
    }
}
