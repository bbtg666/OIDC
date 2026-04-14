using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Moq;
using OidcIdp.Api.Pages;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.UnitTests.Helpers;

namespace OidcIdp.UnitTests;

/// <summary>
/// Unit tests for ProfileModel (GET + POST handlers).
/// Requirements: 11.1, 11.2, 11.3, 11.4, 11.5
/// </summary>
public class ProfilePageTests
{
    private const string SessionCookieName = "oidc_session";
    private const string FakeSessionId = "test-session-id";
    private static readonly Guid FakeUserId = Guid.NewGuid();

    private static Session MakeSession(string? userId = null) => new Session(
        SessionId: FakeSessionId,
        UserId: userId ?? FakeUserId.ToString(),
        ClientId: "direct-login",
        Scopes: new[] { "openid", "profile" },
        CreatedAt: DateTimeOffset.UtcNow,
        ExpiresAt: DateTimeOffset.UtcNow.AddHours(8)
    );

    private static UserProfileResult MakeProfile(Guid? userId = null) => new UserProfileResult(
        UserId: userId ?? FakeUserId,
        Username: UnitTestData.AdminUsername,
        Email: UnitTestData.AdminEmail,
        EmailVerified: true,
        GivenName: UnitTestData.AdminGivenName,
        FamilyName: UnitTestData.AdminFamilyName,
        PictureUrl: null,
        Roles: new[] { "user" },
        CreatedAt: DateTimeOffset.UtcNow.AddDays(-30),
        UpdatedAt: DateTimeOffset.UtcNow
    );

    /// <summary>
    /// Creates a ProfileModel with mocked services and a fake session cookie.
    /// </summary>
    private static (ProfileModel model, Mock<ISessionService> sessionMock, Mock<IUserService> userMock)
        CreateModel(string? cookieValue = FakeSessionId)
    {
        var sessionMock = new Mock<ISessionService>();
        var userMock = new Mock<IUserService>();
        var auditMock = new Mock<IAuditLogger>();

        var model = new ProfileModel(sessionMock.Object, userMock.Object, auditMock.Object);

        // Set up HttpContext with cookie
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

    // ── GET handler ───────────────────────────────────────────────────────────

    [Fact]
    public async Task OnGet_NoCookie_RedirectsToLogin()
    {
        var (model, _, _) = CreateModel(cookieValue: null);

        var result = await model.OnGetAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Login", redirect.Url);
    }

    [Fact]
    public async Task OnGet_InvalidSession_RedirectsToLogin()
    {
        var (model, sessionMock, _) = CreateModel();
        sessionMock.Setup(s => s.GetActiveSessionAsync(FakeSessionId, It.IsAny<CancellationToken>()))
                   .ReturnsAsync((Session?)null);

        var result = await model.OnGetAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Login", redirect.Url);
    }

    [Fact]
    public async Task OnGet_ValidSession_PopulatesProfileAndSession()
    {
        var (model, sessionMock, userMock) = CreateModel();
        var session = MakeSession();
        var profile = MakeProfile();

        sessionMock.Setup(s => s.GetActiveSessionAsync(FakeSessionId, It.IsAny<CancellationToken>()))
                   .ReturnsAsync(session);
        userMock.Setup(u => u.GetProfileAsync(FakeUserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(profile);

        var result = await model.OnGetAsync();

        Assert.IsType<PageResult>(result);
        Assert.NotNull(model.Profile);
        Assert.Equal(UnitTestData.AdminUsername, model.Profile!.Username);
        Assert.Equal(UnitTestData.AdminEmail, model.Profile.Email);
        Assert.NotNull(model.CurrentSession);
        Assert.Equal(FakeSessionId, model.CurrentSession!.SessionId);
    }

    [Fact]
    public async Task OnGet_ValidSession_PrePopulatesFormFields()
    {
        var (model, sessionMock, userMock) = CreateModel();
        sessionMock.Setup(s => s.GetActiveSessionAsync(FakeSessionId, It.IsAny<CancellationToken>()))
                   .ReturnsAsync(MakeSession());
        userMock.Setup(u => u.GetProfileAsync(FakeUserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(MakeProfile());

        await model.OnGetAsync();

        Assert.Equal(UnitTestData.AdminGivenName, model.GivenName);
        Assert.Equal(UnitTestData.AdminFamilyName, model.FamilyName);
    }

    [Fact]
    public async Task OnGet_ProfileNotFound_RedirectsToLogin()
    {
        var (model, sessionMock, userMock) = CreateModel();
        sessionMock.Setup(s => s.GetActiveSessionAsync(FakeSessionId, It.IsAny<CancellationToken>()))
                   .ReturnsAsync(MakeSession());
        userMock.Setup(u => u.GetProfileAsync(FakeUserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync((UserProfileResult?)null);

        var result = await model.OnGetAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Login", redirect.Url);
    }

    // ── POST — update profile ─────────────────────────────────────────────────

    [Fact]
    public async Task OnPost_NoCookie_RedirectsToLogin()
    {
        var (model, _, _) = CreateModel(cookieValue: null);

        var result = await model.OnPostAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Login", redirect.Url);
    }

    [Fact]
    public async Task OnPost_InvalidSession_RedirectsToLogin()
    {
        var (model, sessionMock, _) = CreateModel();
        sessionMock.Setup(s => s.GetActiveSessionAsync(FakeSessionId, It.IsAny<CancellationToken>()))
                   .ReturnsAsync((Session?)null);

        var result = await model.OnPostAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Login", redirect.Url);
    }

    [Fact]
    public async Task OnPost_ValidUpdate_ShowsSuccessMessage()
    {
        var (model, sessionMock, userMock) = CreateModel();
        var updatedProfile = MakeProfile() with { GivenName = "Updated-Given", FamilyName = "Updated-Family" };

        sessionMock.Setup(s => s.GetActiveSessionAsync(FakeSessionId, It.IsAny<CancellationToken>()))
                   .ReturnsAsync(MakeSession());
        userMock.Setup(u => u.GetProfileAsync(FakeUserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(MakeProfile());
        userMock.Setup(u => u.UpdateProfileAsync(FakeUserId, It.IsAny<UpdateProfileRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
        // Second call after update returns updated profile
        userMock.SetupSequence(u => u.GetProfileAsync(FakeUserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(MakeProfile())
                .ReturnsAsync(updatedProfile);

        model.GivenName = "Updated-Given";
        model.FamilyName = "Updated-Family";

        var result = await model.OnPostAsync();

        Assert.IsType<PageResult>(result);
        Assert.NotNull(model.SuccessMessage);
        Assert.Null(model.ErrorMessage);
    }

    [Fact]
    public async Task OnPost_UpdateFails_ShowsErrorMessage()
    {
        var (model, sessionMock, userMock) = CreateModel();

        sessionMock.Setup(s => s.GetActiveSessionAsync(FakeSessionId, It.IsAny<CancellationToken>()))
                   .ReturnsAsync(MakeSession());
        userMock.Setup(u => u.GetProfileAsync(FakeUserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(MakeProfile());
        userMock.Setup(u => u.UpdateProfileAsync(FakeUserId, It.IsAny<UpdateProfileRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);

        var result = await model.OnPostAsync();

        Assert.IsType<PageResult>(result);
        Assert.NotNull(model.ErrorMessage);
        Assert.Null(model.SuccessMessage);
    }

    [Fact]
    public async Task OnPost_PassesCorrectFieldsToUpdateService()
    {
        var (model, sessionMock, userMock) = CreateModel();
        UpdateProfileRequest? capturedRequest = null;

        sessionMock.Setup(s => s.GetActiveSessionAsync(FakeSessionId, It.IsAny<CancellationToken>()))
                   .ReturnsAsync(MakeSession());
        userMock.Setup(u => u.GetProfileAsync(FakeUserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(MakeProfile());
        userMock.Setup(u => u.UpdateProfileAsync(FakeUserId, It.IsAny<UpdateProfileRequest>(), It.IsAny<CancellationToken>()))
                .Callback<Guid, UpdateProfileRequest, CancellationToken>((_, req, _) => capturedRequest = req)
                .ReturnsAsync(true);
        userMock.Setup(u => u.GetProfileAsync(FakeUserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(MakeProfile());

        model.GivenName = "New-Given";
        model.FamilyName = "New-Family";
        model.PictureUrl = "https://example.com/test-pic.jpg";

        await model.OnPostAsync();

        Assert.NotNull(capturedRequest);
        Assert.Equal("New-Given", capturedRequest!.GivenName);
        Assert.Equal("New-Family", capturedRequest.FamilyName);
        Assert.Equal("https://example.com/test-pic.jpg", capturedRequest.PictureUrl);
    }

    // ── POST — global logout ──────────────────────────────────────────────────

    [Fact]
    public async Task OnPostLogout_ValidSession_InvalidatesAllSessionsAndRedirects()
    {
        var (model, sessionMock, _) = CreateModel();
        var session = MakeSession();

        sessionMock.Setup(s => s.GetActiveSessionAsync(FakeSessionId, It.IsAny<CancellationToken>()))
                   .ReturnsAsync(session);
        sessionMock.Setup(s => s.InvalidateAllUserSessionsAsync(session.UserId, It.IsAny<CancellationToken>()))
                   .Returns(Task.CompletedTask);

        var result = await model.OnPostLogoutAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Login", redirect.Url);
        sessionMock.Verify(s => s.InvalidateAllUserSessionsAsync(session.UserId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task OnPostLogout_NoCookie_StillRedirectsToLogin()
    {
        var (model, sessionMock, _) = CreateModel(cookieValue: null);

        var result = await model.OnPostLogoutAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Login", redirect.Url);
        sessionMock.Verify(s => s.InvalidateAllUserSessionsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task OnPostLogout_ExpiredSession_StillRedirectsToLogin()
    {
        var (model, sessionMock, _) = CreateModel();
        sessionMock.Setup(s => s.GetActiveSessionAsync(FakeSessionId, It.IsAny<CancellationToken>()))
                   .ReturnsAsync((Session?)null);

        var result = await model.OnPostLogoutAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Login", redirect.Url);
        sessionMock.Verify(s => s.InvalidateAllUserSessionsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
