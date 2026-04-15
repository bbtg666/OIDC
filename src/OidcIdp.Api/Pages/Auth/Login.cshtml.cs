using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;

namespace OidcIdp.Api.Pages;

public class LoginModel : PageModel
{
    private readonly ICredentialValidator _credentialValidator;
    private readonly IConsentService _consentService;
    private readonly IAuthorizationService _authorizationService;
    private readonly ISessionService _sessionService;
    private readonly IClientRegistry _clientRegistry;
    private readonly IAuditLogger _auditLogger;
    private const string SessionCookieName = "oidc_session";

    public LoginModel(
        ICredentialValidator credentialValidator,
        IConsentService consentService,
        IAuthorizationService authorizationService,
        ISessionService sessionService,
        IClientRegistry clientRegistry,
        IAuditLogger auditLogger)
    {
        _credentialValidator = credentialValidator;
        _consentService = consentService;
        _authorizationService = authorizationService;
        _sessionService = sessionService;
        _clientRegistry = clientRegistry;
        _auditLogger = auditLogger;
    }

    // ── Query / Form params ──────────────────────────────────────────────────

    [BindProperty(SupportsGet = true, Name = "client_id")]
    public string ClientId { get; set; } = string.Empty;

    [BindProperty(SupportsGet = true, Name = "redirect_uri")]
    public string RedirectUri { get; set; } = string.Empty;

    [BindProperty(SupportsGet = true, Name = "scope")]
    public string Scope { get; set; } = "openid";

    [BindProperty(SupportsGet = true, Name = "state")]
    public string? State { get; set; }

    [BindProperty(SupportsGet = true, Name = "nonce")]
    public string? Nonce { get; set; }

    [BindProperty(SupportsGet = true, Name = "code_challenge")]
    public string? CodeChallenge { get; set; }

    [BindProperty(SupportsGet = true, Name = "code_challenge_method")]
    public string? CodeChallengeMethod { get; set; }

    [BindProperty(SupportsGet = true, Name = "response_type")]
    public string ResponseType { get; set; } = "code";

    // ── Form input ───────────────────────────────────────────────────────────

    [BindProperty]
    public string Username { get; set; } = string.Empty;

    [BindProperty]
    public string Password { get; set; } = string.Empty;

    // ── Success flags (query string) ─────────────────────────────────────────

    [BindProperty(SupportsGet = true)]
    public bool Registered { get; set; }

    [BindProperty(SupportsGet = true)]
    public bool Reset { get; set; }

    // ── View data ────────────────────────────────────────────────────────────

    public string? ErrorMessage { get; set; }
    public string? ClientName { get; set; }

    // Có phải đang trong OIDC flow không (có client_id + redirect_uri)
    public bool IsOidcFlow => !string.IsNullOrEmpty(ClientId) && !string.IsNullOrEmpty(RedirectUri);

    // ── GET ──────────────────────────────────────────────────────────────────

    public async Task<IActionResult> OnGetAsync(CancellationToken ct = default)
    {
        // Check existing SSO session
        var sessionId = Request.Cookies[SessionCookieName];
        if (!string.IsNullOrEmpty(sessionId))
        {
            var session = await _sessionService.GetActiveSessionAsync(sessionId, ct);
            if (session != null)
            {
                if (IsOidcFlow)
                {
                    var client = await _clientRegistry.GetClientAsync(ClientId, ct);

                    if (client?.RequireConsent == true)
                    {
                        var sessionScopes = session.Scopes;
                        var consentResult = await _consentService.CheckConsentAsync(session.UserId, ClientId, sessionScopes, ct);

                        if (consentResult.RequiresConsent)
                        {
                            var consentContext = new ConsentContext(
                                UserId: session.UserId,
                                ClientId: ClientId,
                                RedirectUri: RedirectUri,
                                Scope: Scope,
                                State: State,
                                Nonce: Nonce,
                                CodeChallenge: CodeChallenge,
                                CodeChallengeMethod: CodeChallengeMethod
                            );
                            HttpContext.Session.SetString("consent_context", JsonSerializer.Serialize(consentContext));
                            return Redirect("/Consent");
                        }
                    }

                    // First-party or already consented — issue code directly
                    var authRequest = BuildAuthRequest();
                    var code = await _authorizationService.IssueAuthorizationCodeAsync(session.UserId, authRequest, ct);
                    return Redirect(BuildCallbackUrl(code));
                }
                else
                {
                    // Đăng nhập trực tiếp — đã có session, vào trang profile
                    return Redirect("/Profile");
                }
            }
        }

        // Nếu là OIDC flow, load tên client để hiển thị
        if (IsOidcFlow)
        {
            var client = await _clientRegistry.GetClientAsync(ClientId, ct);
            ClientName = client?.ClientName;
        }

        return Page();
    }

    // ── POST ─────────────────────────────────────────────────────────────────

    public async Task<IActionResult> OnPostAsync(CancellationToken ct = default)
    {
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        // Fetch client once — used for ClientName display and RequireConsent check
        OidcClient? oidcClient = null;
        if (IsOidcFlow)
        {
            oidcClient = await _clientRegistry.GetClientAsync(ClientId, ct);
            ClientName = oidcClient?.ClientName;
        }

        // Validate credentials
        var validationResult = await _credentialValidator.ValidateAsync(Username, Password, ct);

        if (!validationResult.IsValid)
        {
            await _auditLogger.LogAsync(new AuditEvent(
                EventType: "login_failure",
                UserId: null,
                ClientId: !string.IsNullOrEmpty(ClientId) ? ClientId : null,
                IpAddress: ipAddress,
                Details: $"Login failed for '{Username}': {validationResult.Error}",
                Timestamp: DateTimeOffset.UtcNow
            ), ct);

            ErrorMessage = validationResult.Error == "account_locked"
                ? "Tài khoản đã bị khóa tạm thời do đăng nhập sai nhiều lần. Vui lòng thử lại sau 15 phút."
                : "Tên đăng nhập hoặc mật khẩu không đúng.";

            return Page();
        }

        var userId = validationResult.UserId;
        if (string.IsNullOrEmpty(userId))
        {
            ErrorMessage = "Tên đăng nhập hoặc mật khẩu không đúng.";
            return Page();
        }

        var scopes = Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        // Tạo SSO session (dùng cho cả 2 flow)
        var sessionClientId = IsOidcFlow ? ClientId : "direct-login";
        var session = await _sessionService.CreateSessionAsync(userId, sessionClientId, scopes, ct);

        Response.Cookies.Append(SessionCookieName, session.SessionId, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Expires = session.ExpiresAt
        });

        try
        {
            await _auditLogger.LogAsync(new AuditEvent(
                EventType: "login_success",
                UserId: userId,
                ClientId: !string.IsNullOrEmpty(ClientId) ? ClientId : null,
                IpAddress: ipAddress,
                Details: $"User '{Username}' logged in via UI" + (IsOidcFlow ? $" (OIDC flow for {ClientId})" : " (direct)"),
                Timestamp: DateTimeOffset.UtcNow
            ), ct);
        }
        catch (Exception ex)
        {
            // Audit log failure should not block login
            Console.Error.WriteLine($"[AuditLogger] Failed to log login_success: {ex.Message}");
        }

        if (IsOidcFlow)
        {
            // Reuse the client fetched at the top of this method
            var client = oidcClient;

            if (client?.RequireConsent == true)
            {
                var consentResult = await _consentService.CheckConsentAsync(userId, ClientId, scopes, ct);

                if (consentResult.RequiresConsent)
                {
                    var consentContext = new ConsentContext(
                        UserId: userId,
                        ClientId: ClientId,
                        RedirectUri: RedirectUri,
                        Scope: Scope,
                        State: State,
                        Nonce: Nonce,
                        CodeChallenge: CodeChallenge,
                        CodeChallengeMethod: CodeChallengeMethod
                    );
                    HttpContext.Session.SetString("consent_context", JsonSerializer.Serialize(consentContext));
                    return Redirect("/Consent");
                }
            }

            // First-party or already consented — issue code directly
            var authRequest = BuildAuthRequest();
            var authCode = await _authorizationService.IssueAuthorizationCodeAsync(userId, authRequest, ct);
            return Redirect(BuildCallbackUrl(authCode));
        }
        else
        {
            // Đăng nhập trực tiếp — vào trang profile
            return Redirect("/Profile");
        }
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private AuthorizationRequest BuildAuthRequest() => new(
        ResponseType: "code",
        ClientId: ClientId,
        RedirectUri: RedirectUri,
        Scope: Scope,
        State: State,
        Nonce: Nonce,
        CodeChallenge: CodeChallenge,
        CodeChallengeMethod: CodeChallengeMethod
    );

    private string BuildCallbackUrl(string code)
    {
        var url = $"{RedirectUri}?code={Uri.EscapeDataString(code)}";
        if (!string.IsNullOrEmpty(State))
            url += $"&state={Uri.EscapeDataString(State)}";
        return url;
    }
}
