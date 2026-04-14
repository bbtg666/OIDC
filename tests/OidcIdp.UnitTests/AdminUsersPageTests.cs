using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Moq;
using OidcIdp.Api.Pages.Admin;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.UnitTests.Helpers;

namespace OidcIdp.UnitTests;

/// <summary>
/// Unit tests for UsersModel (Admin Users page).
/// Requirements: 12.3, 12.4, 12.7, 14.9
/// </summary>
public class AdminUsersPageTests
{
    private const string SessionCookieName = "oidc_session";
    private const string FakeSessionId = "admin-session-id";
    private static readonly Guid AdminUserId = Guid.NewGuid();
    private static readonly Guid TargetUserId = Guid.NewGuid();

    private static Session MakeAdminSession() => new Session(
        SessionId: FakeSessionId,
        UserId: AdminUserId.ToString(),
        ClientId: "direct-login",
        Scopes: new[] { "openid", "profile" },
        CreatedAt: DateTimeOffset.UtcNow,
        ExpiresAt: DateTimeOffset.UtcNow.AddHours(8)
    );

    private static IReadOnlyList<UserListItem> MakeUserList() => new List<UserListItem>
    {
        new UserListItem(
            UserId: TargetUserId,
            Username: UnitTestData.AdminUsername,
            Email: UnitTestData.AdminEmail,
            EmailVerified: true,
            GivenName: UnitTestData.AdminGivenName,
            FamilyName: UnitTestData.AdminFamilyName,
            PictureUrl: null,
            Roles: new[] { "admin", "user" },
            IsActive: true,
            CreatedAt: DateTimeOffset.UtcNow.AddDays(-30)
        ),
        new UserListItem(
            UserId: Guid.NewGuid(),
            Username: UnitTestData.RegularUsername,
            Email: UnitTestData.RegularEmail,
            EmailVerified: false,
            GivenName: UnitTestData.RegularGivenName,
            FamilyName: UnitTestData.RegularFamilyName,
            PictureUrl: null,
            Roles: new[] { "user" },
            IsActive: true,
            CreatedAt: DateTimeOffset.UtcNow.AddDays(-10)
        )
    };

    /// <summary>
    /// Creates a UsersModel with mocked services and optional session cookie.
    /// </summary>
    private static (UsersModel model, Mock<ISessionService> sessionMock, Mock<IUserService> userMock)
        CreateModel(string? cookieValue = FakeSessionId)
    {
        var sessionMock = new Mock<ISessionService>();
        var userMock = new Mock<IUserService>();

        var model = new UsersModel(sessionMock.Object, userMock.Object);

        var httpContext = new DefaultHttpContext();
        if (cookieValue != null)
        {
            httpContext.Request.Headers["Cookie"] = $"{SessionCookieName}={cookieValue}";
        }

        model.PageContext = new PageContext
        {
            HttpContext = httpContext
        };

        return (model, sessionMock, userMock);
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
        var (model, _, _) = CreateModel(cookieValue: null);

        var result = await model.OnGetAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Profile", redirect.Url);
    }

    [Fact]
    public async Task OnGet_NotAdmin_RedirectsToProfile()
    {
        var (model, sessionMock, userMock) = CreateModel();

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
    public async Task OnGet_AdminUser_LoadsUsers()
    {
        var (model, sessionMock, userMock) = CreateModel();
        SetupAdminSession(sessionMock, userMock);
        userMock
            .Setup(u => u.GetAllUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeUserList());

        var result = await model.OnGetAsync();

        Assert.IsType<PageResult>(result);
        Assert.Equal(2, model.Users.Count);
        Assert.Equal(UnitTestData.AdminUsername, model.Users[0].Username);
        Assert.Equal(UnitTestData.RegularUsername, model.Users[1].Username);
    }

    // ── POST — ToggleActive ───────────────────────────────────────────────────

    [Fact]
    public async Task OnPostToggleActive_AdminUser_CallsService()
    {
        var (model, sessionMock, userMock) = CreateModel();
        SetupAdminSession(sessionMock, userMock);
        userMock
            .Setup(u => u.SetUserActiveAsync(TargetUserId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await model.OnPostToggleActiveAsync(TargetUserId, isActive: false);

        Assert.IsType<RedirectToPageResult>(result);
        userMock.Verify(u => u.SetUserActiveAsync(TargetUserId, false, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task OnPostToggleActive_NoSession_RedirectsToProfile()
    {
        var (model, _, _) = CreateModel(cookieValue: null);

        var result = await model.OnPostToggleActiveAsync(TargetUserId, isActive: false);

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Profile", redirect.Url);
    }

    // ── POST — AssignRole ─────────────────────────────────────────────────────

    [Fact]
    public async Task OnPostAssignRole_AdminUser_CallsService()
    {
        var (model, sessionMock, userMock) = CreateModel();
        SetupAdminSession(sessionMock, userMock);
        userMock
            .Setup(u => u.AssignRoleAsync(TargetUserId, "admin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await model.OnPostAssignRoleAsync(TargetUserId, "admin");

        Assert.IsType<RedirectToPageResult>(result);
        userMock.Verify(u => u.AssignRoleAsync(TargetUserId, "admin", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task OnPostAssignRole_NoSession_RedirectsToProfile()
    {
        var (model, _, _) = CreateModel(cookieValue: null);

        var result = await model.OnPostAssignRoleAsync(TargetUserId, "admin");

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Profile", redirect.Url);
    }

    // ── POST — RemoveRole ─────────────────────────────────────────────────────

    [Fact]
    public async Task OnPostRemoveRole_AdminUser_CallsService()
    {
        var (model, sessionMock, userMock) = CreateModel();
        SetupAdminSession(sessionMock, userMock);
        userMock
            .Setup(u => u.RemoveRoleAsync(TargetUserId, "user", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await model.OnPostRemoveRoleAsync(TargetUserId, "user");

        Assert.IsType<RedirectToPageResult>(result);
        userMock.Verify(u => u.RemoveRoleAsync(TargetUserId, "user", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task OnPostRemoveRole_NoSession_RedirectsToProfile()
    {
        var (model, _, _) = CreateModel(cookieValue: null);

        var result = await model.OnPostRemoveRoleAsync(TargetUserId, "user");

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Profile", redirect.Url);
    }

    // ── POST — ResetPassword ──────────────────────────────────────────────────

    [Fact]
    public async Task OnPostResetPassword_AdminUser_CallsService()
    {
        var (model, sessionMock, userMock) = CreateModel();
        SetupAdminSession(sessionMock, userMock);
        userMock
            .Setup(u => u.AdminResetPasswordAsync(TargetUserId, "NewPass123!", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await model.OnPostResetPasswordAsync(TargetUserId, "NewPass123!");

        Assert.IsType<RedirectToPageResult>(result);
        userMock.Verify(u => u.AdminResetPasswordAsync(TargetUserId, "NewPass123!", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task OnPostResetPassword_NoSession_RedirectsToProfile()
    {
        var (model, _, _) = CreateModel(cookieValue: null);

        var result = await model.OnPostResetPasswordAsync(TargetUserId, "NewPass123!");

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Profile", redirect.Url);
    }
}
