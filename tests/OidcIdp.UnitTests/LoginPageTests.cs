using System.Text;
using System.Text.Json;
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
/// Requirements: 2.1, 2.2, 2.3, 2.4, 2.5 — consent flow integration
/// </summary>
public class LoginPageTests
{
    private const string SessionCookieName = "oidc_session";

    // ── MockSession ──────────────────────────────────────────────────────────

    private sealed class MockSession : ISession
    {
        private readonly Dictionary<string, byte[]> _store = new();
        public bool IsAvailable => true;
        public string Id => "mock-session-id";
        public IEnumerable<string> Keys => _store.Keys;
        public void Clear() => _store.Clear();
        public Task CommitAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task LoadAsync(CancellationToken ct = default) => Task.CompletedTask;
        public void Remove(string key) => _store.Remove(key);
        public void Set(string key, byte[] value) => _store[key] = value;
        public bool TryGetValue(string key, out byte[] value)
        {
            if (_store.TryGetValue(key, out var v)) { value = v; return true; }
            value = []; return false;
        }
    }

    // ── Factory helpers ──────────────────────────────────────────────────────

    private static (LoginModel model, MockSession session) CreateModelWithSession(
        Mock<ICredentialValidator> credMock,
        Mock<ISessionService> sessionMock,
        Mock<IConsentService>? consentMock = null,
        Mock<IAuthorizationService>? authMock = null,
        Mock<IClientRegistry>? clientMock = null,
        Mock<IAuditLogger>? auditMock = null,
        string? existingCookieValue = null)
    {
        consentMock ??= new Mock<IConsentService>();
        authMock ??= new Mock<IAuthorizationService>();
        clientMock ??= new Mock<IClientRegistry>();
        auditMock ??= new Mock<IAuditLogger>();

        var model = new LoginModel(
            credMock.Object,
            consentMock.Object,
            authMock.Object,
            sessionMock.Object,
            clientMock.Object,
            auditMock.Object);

        var httpContext = new DefaultHttpContext();
        var mockSession = new MockSession();
        httpContext.Session = mockSession;

        if (existingCookieValue != null)
            httpContext.Request.Headers["Cookie"] = $"{SessionCookieName}={existingCookieValue}";

        model.PageContext = new PageContext { HttpContext = httpContext };
        return (model, mockSession);
    }

    private static LoginModel CreateModel(
        Mock<ICredentialValidator> credMock,
        Mock<ISessionService> sessionMock,
        string? existingCookieValue = null)
    {
        var (model, _) = CreateModelWithSession(credMock, sessionMock,
            existingCookieValue: existingCookieValue);
        return model;
    }

    private static Session MakeSession(string userId, string[] scopes) =>
        new(SessionId: "existing-session", UserId: userId, ClientId: "test-client",
            Scopes: scopes, CreatedAt: DateTimeOffset.UtcNow,
            ExpiresAt: DateTimeOffset.UtcNow.AddHours(8));

    private static OidcClient MakeClient(bool requireConsent) =>
        new("test-client", "Test App", "public",
            ["https://app.example.com/callback"], ["openid", "profile"], ["code"],
            RequireConsent: requireConsent);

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
        credMock.Setup(c => c.ValidateAsync(UnitTestData.AdminUsername, UnitTestData.ValidPassword, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new CredentialValidationResult(IsValid: true, UserId: userId, Error: null));

        var session = new Session(
            SessionId: "new-session",
            UserId: userId,
            ClientId: "direct-login",
            Scopes: ["openid"],
            CreatedAt: DateTimeOffset.UtcNow,
            ExpiresAt: DateTimeOffset.UtcNow.AddHours(8));

        sessionMock.Setup(s => s.CreateSessionAsync(userId, "direct-login", It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(session);

        var model = CreateModel(credMock, sessionMock);
        model.Username = UnitTestData.AdminUsername;
        model.Password = UnitTestData.ValidPassword;
        // No OIDC params → direct login flow

        var result = await model.OnPostAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Profile", redirect.Url);
    }

    // ── Consent-related POST tests ───────────────────────────────────────────

    [Fact]
    public async Task OnPostAsync_ThirdPartyClient_RequiresConsent_RedirectsToConsent()
    {
        // Requirements 2.1, 2.2: third-party client + needs consent → redirect /Consent
        var userId = Guid.NewGuid().ToString();
        var credMock = new Mock<ICredentialValidator>();
        var sessionMock = new Mock<ISessionService>();
        var consentMock = new Mock<IConsentService>();
        var clientMock = new Mock<IClientRegistry>();

        credMock.Setup(c => c.ValidateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CredentialValidationResult(IsValid: true, UserId: userId, Error: null));

        sessionMock.Setup(s => s.CreateSessionAsync(userId, "test-client", It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeSession(userId, ["openid", "profile"]));

        clientMock.Setup(c => c.GetClientAsync("test-client", It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeClient(requireConsent: true));

        consentMock.Setup(c => c.CheckConsentAsync(userId, "test-client", It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ConsentCheckResult(RequiresConsent: true, ScopesRequiringConsent: ["profile"]));

        var (model, _) = CreateModelWithSession(credMock, sessionMock, consentMock, clientMock: clientMock);
        model.Username = "user";
        model.Password = UnitTestData.ValidPassword;
        model.ClientId = "test-client";
        model.RedirectUri = "https://app.example.com/callback";
        model.Scope = "openid profile";

        var result = await model.OnPostAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Consent", redirect.Url);
    }

    [Fact]
    public async Task OnPostAsync_FirstPartyClient_SkipsConsent_IssuesCode()
    {
        // Requirement 2.3: first-party client → issue code directly, no /Consent
        var userId = Guid.NewGuid().ToString();
        var credMock = new Mock<ICredentialValidator>();
        var sessionMock = new Mock<ISessionService>();
        var authMock = new Mock<IAuthorizationService>();
        var clientMock = new Mock<IClientRegistry>();

        credMock.Setup(c => c.ValidateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CredentialValidationResult(IsValid: true, UserId: userId, Error: null));

        sessionMock.Setup(s => s.CreateSessionAsync(userId, "test-client", It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeSession(userId, ["openid"]));

        clientMock.Setup(c => c.GetClientAsync("test-client", It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeClient(requireConsent: false));

        authMock.Setup(a => a.IssueAuthorizationCodeAsync(userId, It.IsAny<AuthorizationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("first-party-code");

        var (model, _) = CreateModelWithSession(credMock, sessionMock, authMock: authMock, clientMock: clientMock);
        model.Username = "user";
        model.Password = UnitTestData.ValidPassword;
        model.ClientId = "test-client";
        model.RedirectUri = "https://app.example.com/callback";
        model.Scope = "openid";

        var result = await model.OnPostAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Contains("code=first-party-code", redirect.Url);
        Assert.NotEqual("/Consent", redirect.Url);
    }

    [Fact]
    public async Task OnPostAsync_ThirdPartyClient_AlreadyConsented_IssuesCode()
    {
        // Requirement 2.4: third-party + already consented → issue code directly
        var userId = Guid.NewGuid().ToString();
        var credMock = new Mock<ICredentialValidator>();
        var sessionMock = new Mock<ISessionService>();
        var consentMock = new Mock<IConsentService>();
        var authMock = new Mock<IAuthorizationService>();
        var clientMock = new Mock<IClientRegistry>();

        credMock.Setup(c => c.ValidateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CredentialValidationResult(IsValid: true, UserId: userId, Error: null));

        sessionMock.Setup(s => s.CreateSessionAsync(userId, "test-client", It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeSession(userId, ["openid", "profile"]));

        clientMock.Setup(c => c.GetClientAsync("test-client", It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeClient(requireConsent: true));

        consentMock.Setup(c => c.CheckConsentAsync(userId, "test-client", It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ConsentCheckResult(RequiresConsent: false, ScopesRequiringConsent: []));

        authMock.Setup(a => a.IssueAuthorizationCodeAsync(userId, It.IsAny<AuthorizationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("already-consented-code");

        var (model, _) = CreateModelWithSession(credMock, sessionMock, consentMock, authMock, clientMock);
        model.Username = "user";
        model.Password = UnitTestData.ValidPassword;
        model.ClientId = "test-client";
        model.RedirectUri = "https://app.example.com/callback";
        model.Scope = "openid profile";

        var result = await model.OnPostAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Contains("code=already-consented-code", redirect.Url);
    }

    [Fact]
    public async Task OnPostAsync_ConsentContextSavedToSession()
    {
        // Requirement 2.5: when redirecting to /Consent, session must contain consent_context
        var userId = Guid.NewGuid().ToString();
        var credMock = new Mock<ICredentialValidator>();
        var sessionMock = new Mock<ISessionService>();
        var consentMock = new Mock<IConsentService>();
        var clientMock = new Mock<IClientRegistry>();

        credMock.Setup(c => c.ValidateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CredentialValidationResult(IsValid: true, UserId: userId, Error: null));

        sessionMock.Setup(s => s.CreateSessionAsync(userId, "test-client", It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeSession(userId, ["openid", "profile"]));

        clientMock.Setup(c => c.GetClientAsync("test-client", It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeClient(requireConsent: true));

        consentMock.Setup(c => c.CheckConsentAsync(userId, "test-client", It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ConsentCheckResult(RequiresConsent: true, ScopesRequiringConsent: ["profile"]));

        var (model, mockSession) = CreateModelWithSession(credMock, sessionMock, consentMock, clientMock: clientMock);
        model.Username = "user";
        model.Password = UnitTestData.ValidPassword;
        model.ClientId = "test-client";
        model.RedirectUri = "https://app.example.com/callback";
        model.Scope = "openid profile";

        await model.OnPostAsync();

        Assert.True(mockSession.TryGetValue("consent_context", out var bytes));
        var json = Encoding.UTF8.GetString(bytes);
        var context = JsonSerializer.Deserialize<ConsentContext>(json);
        Assert.NotNull(context);
        Assert.Equal(userId, context.UserId);
        Assert.Equal("test-client", context.ClientId);
    }

    // ── Consent-related GET (SSO) tests ──────────────────────────────────────

    [Fact]
    public async Task OnGetAsync_SsoSession_ThirdPartyClient_RequiresConsent_RedirectsToConsent()
    {
        // Requirements 2.1, 2.2: existing SSO session + third-party + needs consent → /Consent
        var userId = Guid.NewGuid().ToString();
        var sessionMock = new Mock<ISessionService>();
        var consentMock = new Mock<IConsentService>();
        var clientMock = new Mock<IClientRegistry>();

        sessionMock.Setup(s => s.GetActiveSessionAsync("existing-session", It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeSession(userId, ["openid", "profile"]));

        clientMock.Setup(c => c.GetClientAsync("test-client", It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeClient(requireConsent: true));

        consentMock.Setup(c => c.CheckConsentAsync(userId, "test-client", It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ConsentCheckResult(RequiresConsent: true, ScopesRequiringConsent: ["profile"]));

        var (model, _) = CreateModelWithSession(new Mock<ICredentialValidator>(), sessionMock,
            consentMock, clientMock: clientMock, existingCookieValue: "existing-session");
        model.ClientId = "test-client";
        model.RedirectUri = "https://app.example.com/callback";
        model.Scope = "openid profile";

        var result = await model.OnGetAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Consent", redirect.Url);
    }

    [Fact]
    public async Task OnGetAsync_SsoSession_FirstPartyClient_IssuesCode()
    {
        // Requirement 2.3: existing SSO session + first-party → issue code directly
        var userId = Guid.NewGuid().ToString();
        var sessionMock = new Mock<ISessionService>();
        var authMock = new Mock<IAuthorizationService>();
        var clientMock = new Mock<IClientRegistry>();

        sessionMock.Setup(s => s.GetActiveSessionAsync("existing-session", It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeSession(userId, ["openid"]));

        clientMock.Setup(c => c.GetClientAsync("test-client", It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeClient(requireConsent: false));

        authMock.Setup(a => a.IssueAuthorizationCodeAsync(userId, It.IsAny<AuthorizationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("sso-first-party-code");

        var (model, _) = CreateModelWithSession(new Mock<ICredentialValidator>(), sessionMock,
            authMock: authMock, clientMock: clientMock, existingCookieValue: "existing-session");
        model.ClientId = "test-client";
        model.RedirectUri = "https://app.example.com/callback";
        model.Scope = "openid";

        var result = await model.OnGetAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Contains("code=sso-first-party-code", redirect.Url);
    }
}
