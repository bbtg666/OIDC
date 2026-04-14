using Microsoft.AspNetCore.Mvc;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;

namespace OidcIdp.Api.Controllers;

[ApiController]
public class LoginController : ControllerBase
{
    private readonly ICredentialValidator _credentialValidator;
    private readonly IConsentService _consentService;
    private readonly IAuthorizationService _authorizationService;
    private readonly ISessionService _sessionService;
    private readonly IAuditLogger _auditLogger;
    private const string SessionCookieName = "oidc_session";

    public LoginController(
        ICredentialValidator credentialValidator,
        IConsentService consentService,
        IAuthorizationService authorizationService,
        ISessionService sessionService,
        IAuditLogger auditLogger)
    {
        _credentialValidator = credentialValidator;
        _consentService = consentService;
        _authorizationService = authorizationService;
        _sessionService = sessionService;
        _auditLogger = auditLogger;
    }

    /// <summary>
    /// POST /oauth2/authorize/login
    /// Accepts form: username, password, client_id, redirect_uri, scope, state, nonce, code_challenge, code_challenge_method
    /// </summary>
    [HttpPost("/oauth2/authorize/login")]
    [Consumes("application/x-www-form-urlencoded")]
    public async Task<IActionResult> Login(
        [FromForm] string username,
        [FromForm] string password,
        [FromForm(Name = "client_id")] string clientId,
        [FromForm(Name = "redirect_uri")] string redirectUri,
        [FromForm] string scope,
        [FromForm] string? state,
        [FromForm] string? nonce,
        [FromForm(Name = "code_challenge")] string? codeChallenge,
        [FromForm(Name = "code_challenge_method")] string? codeChallengeMethod,
        CancellationToken ct = default)
    {
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        // Validate credentials
        var validationResult = await _credentialValidator.ValidateAsync(username, password, ct);

        if (!validationResult.IsValid)
        {
            await _auditLogger.LogAsync(new AuditEvent(
                EventType: "login_failure",
                UserId: null,
                ClientId: clientId,
                IpAddress: ipAddress,
                Details: $"Login failed for user '{username}': {validationResult.Error}",
                Timestamp: DateTimeOffset.UtcNow
            ), ct);

            return Unauthorized(new { error = validationResult.Error ?? "invalid_credentials", error_description = "Invalid username or password" });
        }

        var userId = validationResult.UserId!;

        // Check MFA requirement
        if (validationResult.RequiresMfa)
        {
            return Ok(new { mfa_required = true, user_id = userId });
        }

        // Check consent
        var scopes = scope.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var consentResult = await _consentService.CheckConsentAsync(userId, clientId, scopes, ct);

        if (consentResult.RequiresConsent)
        {
            return Ok(new
            {
                consent_required = true,
                scopes = consentResult.ScopesRequiringConsent
            });
        }

        // Issue authorization code
        var request = new AuthorizationRequest(
            ResponseType: "code",
            ClientId: clientId,
            RedirectUri: redirectUri,
            Scope: scope,
            State: state,
            Nonce: nonce,
            CodeChallenge: codeChallenge,
            CodeChallengeMethod: codeChallengeMethod
        );

        var code = await _authorizationService.IssueAuthorizationCodeAsync(userId, request, ct);

        // Create session
        var session = await _sessionService.CreateSessionAsync(userId, clientId, scopes, ct);

        // Set session cookie (HttpOnly)
        Response.Cookies.Append(SessionCookieName, session.SessionId, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            Expires = session.ExpiresAt
        });

        // Log successful login
        await _auditLogger.LogAsync(new AuditEvent(
            EventType: "login_success",
            UserId: userId,
            ClientId: clientId,
            IpAddress: ipAddress,
            Details: $"User '{username}' logged in successfully",
            Timestamp: DateTimeOffset.UtcNow
        ), ct);

        // Redirect to redirect_uri with code and state
        var redirectUrl = $"{redirectUri}?code={Uri.EscapeDataString(code)}";
        if (!string.IsNullOrEmpty(state))
            redirectUrl += $"&state={Uri.EscapeDataString(state)}";

        return Redirect(redirectUrl);
    }
}
