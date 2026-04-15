using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Moq;
using OidcIdp.Api.Pages.Auth;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;

namespace OidcIdp.UnitTests;

/// <summary>
/// Unit tests for ConsentModel (Consent Razor Page).
/// Requirements: 3.x, 4.x, 5.x, 9.x
/// </summary>
public class ConsentPageTests
{
    private const string SessionCookieName = "oidc_session";
    private const string ConsentContextKey = "consent_context";

    // ── MockSession ──────────────────────────────────────────────────────────

    /// <summary>Simple ISession implementation backed by a Dictionary.</summary>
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
            if (_store.TryGetValue(key, out var v))
            {
                value = v;
                return true;
            }
            value = [];
            return false;
        }
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static ConsentModel CreateModel(
        Mock<IClientRegistry> clientMock,
        Mock<IConsentService> consentMock,
        Mock<IAuthorizationService> authMock,
        Mock<IAuditLogger> auditMock,
        bool hasCookie = true,
        ConsentContext? consentContext = null)
    {
        var model = new ConsentModel(
            clientMock.Object,
            consentMock.Object,
            authMock.Object,
            auditMock.Object);

        var httpContext = new DefaultHttpContext();
        var mockSession = new MockSession();
        httpContext.Session = mockSession;

        if (hasCookie)
            httpContext.Request.Headers["Cookie"] = $"{SessionCookieName}=valid-session-id";

        if (consentContext != null)
        {
            var json = JsonSerializer.Serialize(consentContext);
            mockSession.Set(ConsentContextKey, Encoding.UTF8.GetBytes(json));
        }

        model.PageContext = new PageContext { HttpContext = httpContext };
        return model;
    }

    private static ConsentContext MakeContext(
        string userId = "11111111-1111-1111-1111-111111111111",
        string clientId = "test-client",
        string redirectUri = "https://app.example.com/callback",
        string scope = "openid profile",
        string? state = null) =>
        new(UserId: userId, ClientId: clientId, RedirectUri: redirectUri,
            Scope: scope, State: state, Nonce: null, CodeChallenge: null, CodeChallengeMethod: null);

    // ── GET tests ────────────────────────────────────────────────────────────

    [Fact]
    public async Task OnGetAsync_NoSessionCookie_RedirectsToLogin()
    {
        var model = CreateModel(
            new Mock<IClientRegistry>(), new Mock<IConsentService>(),
            new Mock<IAuthorizationService>(), new Mock<IAuditLogger>(),
            hasCookie: false);

        var result = await model.OnGetAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Login", redirect.Url);
    }

    [Fact]
    public async Task OnGetAsync_NoConsentContext_RedirectsToLogin()
    {
        var model = CreateModel(
            new Mock<IClientRegistry>(), new Mock<IConsentService>(),
            new Mock<IAuthorizationService>(), new Mock<IAuditLogger>(),
            hasCookie: true, consentContext: null);

        var result = await model.OnGetAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Login", redirect.Url);
    }

    [Fact]
    public async Task OnGetAsync_ValidContext_RendersPage()
    {
        var context = MakeContext(scope: "openid profile email");
        var clientMock = new Mock<IClientRegistry>();
        var consentMock = new Mock<IConsentService>();

        clientMock.Setup(c => c.GetClientAsync("test-client", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OidcClient("test-client", "Test App", "public",
                ["https://app.example.com/callback"], ["openid", "profile", "email"], ["code"]));

        consentMock.Setup(c => c.CheckConsentAsync(context.UserId, "test-client",
                It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ConsentCheckResult(RequiresConsent: true,
                ScopesRequiringConsent: ["profile", "email"]));

        var model = CreateModel(clientMock, consentMock,
            new Mock<IAuthorizationService>(), new Mock<IAuditLogger>(),
            hasCookie: true, consentContext: context);

        var result = await model.OnGetAsync();

        Assert.IsType<PageResult>(result);
        Assert.Equal(2, model.ScopesRequiringConsent.Length);
        Assert.Contains("profile", model.ScopesRequiringConsent);
        Assert.Contains("email", model.ScopesRequiringConsent);
    }

    [Fact]
    public async Task OnGetAsync_AlreadyConsented_IssuesCodeAndRedirects()
    {
        var context = MakeContext(scope: "openid profile", state: "abc123");
        var clientMock = new Mock<IClientRegistry>();
        var consentMock = new Mock<IConsentService>();
        var authMock = new Mock<IAuthorizationService>();

        clientMock.Setup(c => c.GetClientAsync("test-client", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OidcClient("test-client", "Test App", "public",
                ["https://app.example.com/callback"], ["openid", "profile"], ["code"]));

        consentMock.Setup(c => c.CheckConsentAsync(context.UserId, "test-client",
                It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ConsentCheckResult(RequiresConsent: false, ScopesRequiringConsent: []));

        authMock.Setup(a => a.IssueAuthorizationCodeAsync(context.UserId,
                It.IsAny<AuthorizationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("auth-code-xyz");

        var model = CreateModel(clientMock, consentMock, authMock, new Mock<IAuditLogger>(),
            hasCookie: true, consentContext: context);

        var result = await model.OnGetAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Contains("code=auth-code-xyz", redirect.Url);
        Assert.Contains("state=abc123", redirect.Url);
    }

    [Fact]
    public async Task OnGetAsync_InvalidUserId_RedirectsToLogin()
    {
        var context = MakeContext(userId: ""); // empty userId
        var model = CreateModel(
            new Mock<IClientRegistry>(), new Mock<IConsentService>(),
            new Mock<IAuthorizationService>(), new Mock<IAuditLogger>(),
            hasCookie: true, consentContext: context);

        var result = await model.OnGetAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Login", redirect.Url);
    }

    // ── POST Allow tests ─────────────────────────────────────────────────────

    [Fact]
    public async Task OnPostAllowAsync_ValidContext_SavesConsentAndIssuesCode()
    {
        var context = MakeContext(scope: "openid profile", state: "state-xyz");
        var consentMock = new Mock<IConsentService>();
        var authMock = new Mock<IAuthorizationService>();

        authMock.Setup(a => a.IssueAuthorizationCodeAsync(context.UserId,
                It.IsAny<AuthorizationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("code-allow-123");

        var model = CreateModel(new Mock<IClientRegistry>(), consentMock, authMock,
            new Mock<IAuditLogger>(), hasCookie: true, consentContext: context);

        var result = await model.OnPostAllowAsync();

        consentMock.Verify(c => c.SaveConsentAsync(context.UserId, "test-client",
            It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()), Times.Once);
        authMock.Verify(a => a.IssueAuthorizationCodeAsync(context.UserId,
            It.IsAny<AuthorizationRequest>(), It.IsAny<CancellationToken>()), Times.Once);

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Contains("code=code-allow-123", redirect.Url);
        Assert.Contains("state=state-xyz", redirect.Url);
    }

    [Fact]
    public async Task OnPostAllowAsync_NoContext_RedirectsToLogin()
    {
        var model = CreateModel(
            new Mock<IClientRegistry>(), new Mock<IConsentService>(),
            new Mock<IAuthorizationService>(), new Mock<IAuditLogger>(),
            hasCookie: true, consentContext: null);

        var result = await model.OnPostAllowAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Login", redirect.Url);
    }

    [Fact]
    public async Task OnPostAllowAsync_AuditLogConsentGranted()
    {
        var context = MakeContext();
        var auditMock = new Mock<IAuditLogger>();
        var authMock = new Mock<IAuthorizationService>();
        authMock.Setup(a => a.IssueAuthorizationCodeAsync(It.IsAny<string>(),
                It.IsAny<AuthorizationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("code-audit");

        var model = CreateModel(new Mock<IClientRegistry>(), new Mock<IConsentService>(),
            authMock, auditMock, hasCookie: true, consentContext: context);

        await model.OnPostAllowAsync();

        auditMock.Verify(a => a.LogAsync(
            It.Is<AuditEvent>(e => e.EventType == "consent_granted"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── POST Deny tests ──────────────────────────────────────────────────────

    [Fact]
    public async Task OnPostDenyAsync_ValidContext_RedirectsWithAccessDenied()
    {
        var context = MakeContext(redirectUri: "https://app.example.com/callback");
        var model = CreateModel(new Mock<IClientRegistry>(), new Mock<IConsentService>(),
            new Mock<IAuthorizationService>(), new Mock<IAuditLogger>(),
            hasCookie: true, consentContext: context);

        var result = await model.OnPostDenyAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Contains("error=access_denied", redirect.Url);
        Assert.StartsWith("https://app.example.com/callback", redirect.Url);
    }

    [Fact]
    public async Task OnPostDenyAsync_WithState_IncludesStateInRedirect()
    {
        var context = MakeContext(state: "my-state-value");
        var model = CreateModel(new Mock<IClientRegistry>(), new Mock<IConsentService>(),
            new Mock<IAuthorizationService>(), new Mock<IAuditLogger>(),
            hasCookie: true, consentContext: context);

        var result = await model.OnPostDenyAsync();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Contains("state=my-state-value", redirect.Url);
    }

    [Fact]
    public async Task OnPostDenyAsync_NoCodeIssued()
    {
        var context = MakeContext();
        var authMock = new Mock<IAuthorizationService>();
        var model = CreateModel(new Mock<IClientRegistry>(), new Mock<IConsentService>(),
            authMock, new Mock<IAuditLogger>(), hasCookie: true, consentContext: context);

        await model.OnPostDenyAsync();

        authMock.Verify(a => a.IssueAuthorizationCodeAsync(It.IsAny<string>(),
            It.IsAny<AuthorizationRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task OnPostDenyAsync_AuditLogConsentDenied()
    {
        var context = MakeContext();
        var auditMock = new Mock<IAuditLogger>();
        var model = CreateModel(new Mock<IClientRegistry>(), new Mock<IConsentService>(),
            new Mock<IAuthorizationService>(), auditMock, hasCookie: true, consentContext: context);

        await model.OnPostDenyAsync();

        auditMock.Verify(a => a.LogAsync(
            It.Is<AuditEvent>(e => e.EventType == "consent_denied"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task OnPostDenyAsync_NoConsentSaved()
    {
        var context = MakeContext();
        var consentMock = new Mock<IConsentService>();
        var model = CreateModel(new Mock<IClientRegistry>(), consentMock,
            new Mock<IAuthorizationService>(), new Mock<IAuditLogger>(),
            hasCookie: true, consentContext: context);

        await model.OnPostDenyAsync();

        consentMock.Verify(c => c.SaveConsentAsync(It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
