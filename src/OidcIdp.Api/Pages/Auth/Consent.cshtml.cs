using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;

namespace OidcIdp.Api.Pages.Auth;

public class ConsentModel : PageModel
{
    private readonly IClientRegistry _clientRegistry;
    private readonly IConsentService _consentService;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAuditLogger _auditLogger;
    private const string SessionCookieName = "oidc_session";

    private static readonly Dictionary<string, string> _scopeDescriptions = new()
    {
        ["openid"]         = "Xác minh danh tính của bạn",
        ["profile"]        = "Xem thông tin cá nhân (tên, ảnh đại diện)",
        ["email"]          = "Xem địa chỉ email của bạn",
        ["offline_access"] = "Duy trì quyền truy cập khi bạn không online",
    };

    public ConsentModel(
        IClientRegistry clientRegistry,
        IConsentService consentService,
        IAuthorizationService authorizationService,
        IAuditLogger auditLogger)
    {
        _clientRegistry = clientRegistry;
        _consentService = consentService;
        _authorizationService = authorizationService;
        _auditLogger = auditLogger;
    }

    // ── View properties ──────────────────────────────────────────────────────

    public string? ClientName { get; set; }
    public string[] ScopesRequiringConsent { get; set; } = [];
    public Dictionary<string, string> ScopeDescriptions => _scopeDescriptions;

    // ── GET ──────────────────────────────────────────────────────────────────

    public async Task<IActionResult> OnGetAsync(CancellationToken ct = default)
    {
        // 1. Check oidc_session cookie
        if (string.IsNullOrEmpty(Request.Cookies[SessionCookieName]))
            return Redirect("/Login");

        // 2. Read ConsentContext from session
        var contextJson = HttpContext.Session.GetString("consent_context");
        if (string.IsNullOrEmpty(contextJson))
            return Redirect("/Login");

        // 3. Deserialize
        ConsentContext? context;
        try
        {
            context = JsonSerializer.Deserialize<ConsentContext>(contextJson);
        }
        catch
        {
            return Redirect("/Login");
        }

        if (context is null)
            return Redirect("/Login");

        // 4. Validate userId
        if (string.IsNullOrEmpty(context.UserId))
            return Redirect("/Login");

        // 5. Load client
        var client = await _clientRegistry.GetClientAsync(context.ClientId, ct);
        if (client is null)
            return Redirect("/Login");

        // 6. Set ClientName
        ClientName = client.ClientName;

        // 7. Check consent
        var scopes = context.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var consentResult = await _consentService.CheckConsentAsync(context.UserId, context.ClientId, scopes, ct);

        // 8. Race condition — already consented
        if (!consentResult.RequiresConsent)
        {
            var authRequest = BuildAuthRequest(context);
            var code = await _authorizationService.IssueAuthorizationCodeAsync(context.UserId, authRequest, ct);
            HttpContext.Session.Remove("consent_context");
            return Redirect(BuildCallbackUrl(code, context));
        }

        // 9. Set scopes requiring consent
        ScopesRequiringConsent = consentResult.ScopesRequiringConsent;

        // 10. Render page
        return Page();
    }

    // ── POST Allow ───────────────────────────────────────────────────────────

    public async Task<IActionResult> OnPostAllowAsync(CancellationToken ct = default)
    {
        // Validate session + context
        if (string.IsNullOrEmpty(Request.Cookies[SessionCookieName]))
            return Redirect("/Login");

        var contextJson = HttpContext.Session.GetString("consent_context");
        if (string.IsNullOrEmpty(contextJson))
            return Redirect("/Login");

        ConsentContext? context;
        try
        {
            context = JsonSerializer.Deserialize<ConsentContext>(contextJson);
        }
        catch
        {
            return Redirect("/Login");
        }

        if (context is null || string.IsNullOrEmpty(context.UserId))
            return Redirect("/Login");

        // Save consent with full scope list from context
        var allScopes = context.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        await _consentService.SaveConsentAsync(context.UserId, context.ClientId, allScopes, ct);

        // Issue authorization code
        var authRequest = BuildAuthRequest(context);
        var code = await _authorizationService.IssueAuthorizationCodeAsync(context.UserId, authRequest, ct);

        // Audit log
        try
        {
            await _auditLogger.LogAsync(new AuditEvent(
                EventType: "consent_granted",
                UserId: context.UserId,
                ClientId: context.ClientId,
                IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                Details: $"User granted consent for scopes: {context.Scope}",
                Timestamp: DateTimeOffset.UtcNow
            ), ct);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[AuditLogger] Failed to log consent_granted: {ex.Message}");
        }

        // Remove consent context from session
        HttpContext.Session.Remove("consent_context");

        return Redirect(BuildCallbackUrl(code, context));
    }

    // ── POST Deny ────────────────────────────────────────────────────────────

    public async Task<IActionResult> OnPostDenyAsync(CancellationToken ct = default)
    {
        // Validate session + context
        if (string.IsNullOrEmpty(Request.Cookies[SessionCookieName]))
            return Redirect("/Login");

        var contextJson = HttpContext.Session.GetString("consent_context");
        if (string.IsNullOrEmpty(contextJson))
            return Redirect("/Login");

        ConsentContext? context;
        try
        {
            context = JsonSerializer.Deserialize<ConsentContext>(contextJson);
        }
        catch
        {
            return Redirect("/Login");
        }

        if (context is null || string.IsNullOrEmpty(context.UserId))
            return Redirect("/Login");

        // Audit log
        try
        {
            await _auditLogger.LogAsync(new AuditEvent(
                EventType: "consent_denied",
                UserId: context.UserId,
                ClientId: context.ClientId,
                IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                Details: $"User denied consent for client {context.ClientId}",
                Timestamp: DateTimeOffset.UtcNow
            ), ct);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[AuditLogger] Failed to log consent_denied: {ex.Message}");
        }

        // Remove consent context from session
        HttpContext.Session.Remove("consent_context");

        return Redirect(BuildDenyUrl(context));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static AuthorizationRequest BuildAuthRequest(ConsentContext context) => new(
        ResponseType: "code",
        ClientId: context.ClientId,
        RedirectUri: context.RedirectUri,
        Scope: context.Scope,
        State: context.State,
        Nonce: context.Nonce,
        CodeChallenge: context.CodeChallenge,
        CodeChallengeMethod: context.CodeChallengeMethod
    );

    private static string BuildCallbackUrl(string code, ConsentContext context)
    {
        var url = $"{context.RedirectUri}?code={Uri.EscapeDataString(code)}";
        if (!string.IsNullOrEmpty(context.State))
            url += $"&state={Uri.EscapeDataString(context.State)}";
        return url;
    }

    private static string BuildDenyUrl(ConsentContext context)
    {
        var url = $"{context.RedirectUri}?error=access_denied&error_description=User+denied+access";
        if (!string.IsNullOrEmpty(context.State))
            url += $"&state={Uri.EscapeDataString(context.State)}";
        return url;
    }
}
