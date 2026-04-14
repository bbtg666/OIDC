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
/// Unit tests for LoginModel redirect behavior.
/// Requirements: 11.1 — direct login redirects to /Profile (not /Account)
/// </summary>
public class LoginPageTests
{
    private const string SessionCookieName = "oidc_session";

    private static LoginModel CreateModel(
        Mock<ICredentialValidator> credMock,
        Mock<ISessionService> sessionMock,
        string? existingCookieValue = null)
    {
        var consentMock = new Mock<IConsentService>();
        var authMock = new Mock<IAuthorizationService>();
        var clientMock = new Mock<IClientRegistry>();
        var auditMock = new Mock<IAuditLogger>();

        var model = new LoginModel(
            credMock.Object,
            consentMock.Object,
            authMock.Object,
            sessionMock.Object,
            clientMock.Object,
            auditMock.Object);

        var httpContext = new DefaultHttpContext();
        if (existingCookieValue != null)
        {
            httpContext.Request.Headers["Cookie"] = $"{SessionCookieName}={existingCookieValue}";
        }

        // Provide a writable response for cookie operations
        model.PageContext = new PageContext { HttpContext = httpContext };

        return model;
    }

    [Fact]
    public async Task OnGet_ExistingValidSession_DirectLogin_RedirectsToProfile()
    {
        // Requirement 11.1: existing session on direct login → /Profile
        var credMock = new Mock<ICredentialValidator>();
        var sessionMock = new Mock<ISessionService>();

        var session = new Session(
            SessionId: "existing-session",
            UserId: Guid.NewGuid().ToString(),
            ClientId: "direct-login",
            Scopes: new[] { "openid" },
            CreatedAt: DateTimeOffset.UtcNow,
            ExpiresAt: DateTimeOffset.UtcNow.AddHours(8));

        sessionMock.Setup(s => s.GetActiveSessionAsync("existing-session", It.IsAny<CancellationToken>()))
                   .ReturnsAsync(session);

        var model = CreateModel(credMock, sessionMock, existingCookieValue: "existing-session");
        // No OIDC params → direct login flow

        var result = await model.OnGetAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Profile", redirect.Url);
    }

    [Fact]
    public async Task OnPost_DirectLogin_SuccessfulCredentials_RedirectsToProfile()
    {
        // Requirement 11.1: successful direct login → /Profile
        var credMock = new Mock<ICredentialValidator>();
        var sessionMock = new Mock<ISessionService>();

        var userId = Guid.NewGuid().ToString();
        credMock.Setup(c => c.ValidateAsync(UnitTestData.AdminUsername, "test-password", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new CredentialValidationResult(IsValid: true, UserId: userId, Error: null));

        var session = new Session(
            SessionId: "new-session",
            UserId: userId,
            ClientId: "direct-login",
            Scopes: new[] { "openid" },
            CreatedAt: DateTimeOffset.UtcNow,
            ExpiresAt: DateTimeOffset.UtcNow.AddHours(8));

        sessionMock.Setup(s => s.CreateSessionAsync(userId, "direct-login", It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(session);

        var model = CreateModel(credMock, sessionMock);
        model.Username = UnitTestData.AdminUsername;
        model.Password = "test-password";
        // No OIDC params → direct login flow

        var result = await model.OnPostAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Profile", redirect.Url);
    }
}
