using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;

namespace OidcIdp.Api.Pages;

public class AccountModel : PageModel
{
    private readonly ISessionService _sessionService;
    private readonly IAuditLogger _auditLogger;
    private const string SessionCookieName = "oidc_session";

    public AccountModel(ISessionService sessionService, IAuditLogger auditLogger)
    {
        _sessionService = sessionService;
        _auditLogger = auditLogger;
    }

    public Session? CurrentSession { get; set; }
    public string? UserId { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct = default)
    {
        var sessionId = Request.Cookies[SessionCookieName];
        if (string.IsNullOrEmpty(sessionId))
            return Redirect("/Login");

        CurrentSession = await _sessionService.GetActiveSessionAsync(sessionId, ct);
        if (CurrentSession == null)
            return Redirect("/Login");

        UserId = CurrentSession.UserId;
        return Page();
    }

    public async Task<IActionResult> OnPostLogoutAsync(CancellationToken ct = default)
    {
        var sessionId = Request.Cookies[SessionCookieName];
        if (!string.IsNullOrEmpty(sessionId))
        {
            var session = await _sessionService.GetActiveSessionAsync(sessionId, ct);
            if (session != null)
            {
                await _sessionService.InvalidateAllUserSessionsAsync(session.UserId, ct);
                await _auditLogger.LogAsync(new AuditEvent(
                    EventType: "logout",
                    UserId: session.UserId,
                    ClientId: null,
                    IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
                    Details: "User logged out from Account page",
                    Timestamp: DateTimeOffset.UtcNow
                ), ct);
            }
        }

        Response.Cookies.Delete(SessionCookieName);
        return Redirect("/Login");
    }
}
