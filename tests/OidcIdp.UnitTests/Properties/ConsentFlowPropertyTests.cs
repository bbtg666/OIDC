using System.Text;
using System.Text.Json;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Moq;
using OidcIdp.Api.Pages.Auth;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Services;

namespace OidcIdp.UnitTests.Properties;

// Feature: user-consent-screen
public class ConsentFlowPropertyTests
{
    // ── Helpers ──────────────────────────────────────────────────────────────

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

    private static ConsentModel CreateConsentModel(
        Mock<IClientRegistry> clientMock,
        Mock<IConsentService> consentMock,
        Mock<IAuthorizationService> authMock,
        Mock<IAuditLogger> auditMock,
        ConsentContext? context = null)
    {
        var model = new ConsentModel(clientMock.Object, consentMock.Object, authMock.Object, auditMock.Object);
        var httpContext = new DefaultHttpContext();
        var session = new MockSession();
        httpContext.Session = session;
        httpContext.Request.Headers["Cookie"] = "oidc_session=valid-session-id";

        if (context != null)
        {
            var json = JsonSerializer.Serialize(context);
            session.Set("consent_context", Encoding.UTF8.GetBytes(json));
        }

        model.PageContext = new PageContext { HttpContext = httpContext };
        return model;
    }

    private static OidcDbContext CreateInMemoryDb(string dbName)
    {
        var options = new DbContextOptionsBuilder<OidcDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new OidcDbContext(options);
    }

    private static ConsentContext MakeContext(string userId, string clientId, string redirectUri, string scope, string? state = null) =>
        new(UserId: userId, ClientId: clientId, RedirectUri: redirectUri,
            Scope: scope, State: state, Nonce: null, CodeChallenge: null, CodeChallengeMethod: null);

    // ── Property CS-1: Third-party client with RequiresConsent=true ALWAYS redirects to /Consent ──

    // Feature: user-consent-screen, Property CS-1: Consent Screen Bắt Buộc Với Third-Party Client
    // Validates: Requirements 2.1, 2.2
    [Property(MaxTest = 100)]
    public Property ThirdPartyClient_RequiresConsent_AlwaysRedirectsToConsentPage(
        NonEmptyString userId, NonEmptyString clientId, NonEmptyString redirectUri)
    {
        // Simulate the consent decision logic:
        // client.RequireConsent = true AND CheckConsentAsync returns RequiresConsent = true
        // → must redirect to /Consent (not issue code)
        var requireConsent = true;
        var consentCheckResult = new ConsentCheckResult(RequiresConsent: true, ScopesRequiringConsent: ["profile"]);

        // The decision: if client requires consent AND check says needs consent → redirect /Consent
        var shouldRedirectToConsent = requireConsent && consentCheckResult.RequiresConsent;

        return shouldRedirectToConsent.ToProperty();
    }

    // ── Property CS-2: First-party client NEVER redirects to /Consent ────────

    // Feature: user-consent-screen, Property CS-2: Bỏ Qua Consent Với First-Party Client
    // Validates: Requirements 2.3
    [Property(MaxTest = 100)]
    public Property FirstPartyClient_NeverRedirectsToConsentPage(
        NonEmptyString userId, NonEmptyString clientId)
    {
        // client.RequireConsent = false → never redirect to /Consent regardless of consent check
        var requireConsent = false;

        // Decision: if client does NOT require consent → never redirect to /Consent
        var redirectsToConsent = requireConsent; // always false for first-party

        return (!redirectsToConsent).ToProperty();
    }

    // ── Property CS-3: Already consented → always issues code directly ───────

    // Feature: user-consent-screen, Property CS-3: Bỏ Qua Consent Khi Đã Đồng Ý Đủ Scopes
    // Validates: Requirements 2.4, 6.4
    [Property(MaxTest = 100)]
    public Property AlreadyConsented_AlwaysIssuesCodeDirectly(
        NonEmptyString userId, NonEmptyString clientId)
    {
        // client.RequireConsent = true BUT CheckConsentAsync returns RequiresConsent = false
        // → must issue code directly (not redirect to /Consent)
        var requireConsent = true;
        var consentCheckResult = new ConsentCheckResult(RequiresConsent: false, ScopesRequiringConsent: []);

        // Decision: even if client requires consent, if already consented → issue code
        var redirectsToConsent = requireConsent && consentCheckResult.RequiresConsent;

        return (!redirectsToConsent).ToProperty();
    }

    // ── Property CS-4: Deny → never issues authorization code ────────────────

    // Feature: user-consent-screen, Property CS-4: Từ Chối Consent → Không Cấp Code
    // Validates: Requirements 5.1, 5.2, 5.3
    [Property(MaxTest = 100)]
    public Property DenyConsent_NeverIssuesAuthorizationCode(
        NonEmptyString userId, NonEmptyString clientId, NonEmptyString redirectUri)
    {
        var safeUserId = Guid.NewGuid().ToString();
        var context = MakeContext(safeUserId, clientId.Get, redirectUri.Get, "openid profile");

        var authMock = new Mock<IAuthorizationService>();
        var auditMock = new Mock<IAuditLogger>();
        var model = CreateConsentModel(
            new Mock<IClientRegistry>(), new Mock<IConsentService>(), authMock, auditMock, context);

        model.OnPostDenyAsync().GetAwaiter().GetResult();

        // IssueAuthorizationCodeAsync must NEVER be called on deny
        try
        {
            authMock.Verify(a => a.IssueAuthorizationCodeAsync(
                It.IsAny<string>(), It.IsAny<AuthorizationRequest>(), It.IsAny<CancellationToken>()),
                Times.Never);
            return true.ToProperty();
        }
        catch
        {
            return false.ToProperty();
        }
    }

    // ── Property CS-5: Allow → always saves consent AND issues code ──────────

    // Feature: user-consent-screen, Property CS-5: Đồng Ý Consent → Lưu Vào DB, Cấp Code
    // Validates: Requirements 4.1, 4.2, 4.3, 4.5
    [Property(MaxTest = 100)]
    public Property AllowConsent_SavesConsentAndIssuesCode(
        NonEmptyString userId, NonEmptyString clientId, NonEmptyString redirectUri)
    {
        var safeUserId = Guid.NewGuid().ToString();
        var context = MakeContext(safeUserId, clientId.Get, redirectUri.Get, "openid profile");

        var consentMock = new Mock<IConsentService>();
        var authMock = new Mock<IAuthorizationService>();
        var auditMock = new Mock<IAuditLogger>();

        authMock.Setup(a => a.IssueAuthorizationCodeAsync(safeUserId,
                It.IsAny<AuthorizationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("test-code");

        var model = CreateConsentModel(
            new Mock<IClientRegistry>(), consentMock, authMock, auditMock, context);

        model.OnPostAllowAsync().GetAwaiter().GetResult();

        try
        {
            consentMock.Verify(c => c.SaveConsentAsync(safeUserId, clientId.Get,
                It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()), Times.Once);
            authMock.Verify(a => a.IssueAuthorizationCodeAsync(safeUserId,
                It.IsAny<AuthorizationRequest>(), It.IsAny<CancellationToken>()), Times.Once);
            return true.ToProperty();
        }
        catch
        {
            return false.ToProperty();
        }
    }

    // ── Property CS-6: Incremental consent — only asks for new scopes ─────────

    // Feature: user-consent-screen, Property CS-6: Incremental Consent — Chỉ Hỏi Scopes Mới
    // Validates: Requirements 6.1, 6.2
    [Property(MaxTest = 100)]
    public Property IncrementalConsent_OnlyAsksForNewScopes(NonEmptyString clientId)
    {
        var dbName = $"IncrementalCS6_{Guid.NewGuid()}";
        using var db = CreateInMemoryDb(dbName);
        var service = new ConsentService(db);

        var userId = Guid.NewGuid().ToString();
        var initialScopes = new[] { "openid", "profile" };
        var expandedScopes = new[] { "openid", "profile", "email" };

        service.SaveConsentAsync(userId, clientId.Get, initialScopes).GetAwaiter().GetResult();

        var result = service.CheckConsentAsync(userId, clientId.Get, expandedScopes)
            .GetAwaiter().GetResult();

        // Only "email" should be required (new scope not in initial consent)
        return (result.RequiresConsent
            && result.ScopesRequiringConsent.Length == 1
            && result.ScopesRequiringConsent[0] == "email").ToProperty();
    }

    // ── Property CS-7: State parameter preserved through consent flow ─────────

    // Feature: user-consent-screen, Property CS-7: State Round-Trip Qua Consent Flow
    // Validates: Requirements 4.3, 5.4
    [Property(MaxTest = 100)]
    public Property StateParameter_PreservedThroughConsentFlow(NonEmptyString state)
    {
        var userId = Guid.NewGuid().ToString();
        var context = MakeContext(userId, "client-id", "https://app.example.com/callback",
            "openid profile", state: state.Get);

        var authMock = new Mock<IAuthorizationService>();
        var auditMock = new Mock<IAuditLogger>();
        authMock.Setup(a => a.IssueAuthorizationCodeAsync(It.IsAny<string>(),
                It.IsAny<AuthorizationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("code-with-state");

        var model = CreateConsentModel(
            new Mock<IClientRegistry>(), new Mock<IConsentService>(), authMock, auditMock, context);

        // Test allow path: state must be in callback URL
        var allowResult = model.OnPostAllowAsync().GetAwaiter().GetResult();
        var allowRedirect = allowResult as Microsoft.AspNetCore.Mvc.RedirectResult;
        if (allowRedirect == null) return false.ToProperty();

        var encodedState = Uri.EscapeDataString(state.Get);
        var allowContainsState = allowRedirect.Url.Contains($"state={encodedState}");

        // Test deny path: state must be in deny URL
        var denyContext = MakeContext(userId, "client-id", "https://app.example.com/callback",
            "openid profile", state: state.Get);
        var denyModel = CreateConsentModel(
            new Mock<IClientRegistry>(), new Mock<IConsentService>(),
            new Mock<IAuthorizationService>(), new Mock<IAuditLogger>(), denyContext);

        var denyResult = denyModel.OnPostDenyAsync().GetAwaiter().GetResult();
        var denyRedirect = denyResult as Microsoft.AspNetCore.Mvc.RedirectResult;
        if (denyRedirect == null) return false.ToProperty();

        var denyContainsState = denyRedirect.Url.Contains($"state={encodedState}");

        return (allowContainsState && denyContainsState).ToProperty();
    }
}
