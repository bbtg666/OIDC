using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Mvc;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;

namespace OidcIdp.Api.Controllers;

[ApiController]
public class LogoutController : ControllerBase
{
    private readonly ISessionService _sessionService;
    private readonly IAuditLogger _auditLogger;
    private const string SessionCookieName = "oidc_session";

    public LogoutController(
        ISessionService sessionService,
        IAuditLogger auditLogger)
    {
        _sessionService = sessionService;
        _auditLogger = auditLogger;
    }

    /// <summary>
    /// POST /oauth2/logout
    /// Global logout — invalidates all sessions for the user
    /// </summary>
    [HttpPost("/oauth2/logout")]
    public async Task<IActionResult> Logout(CancellationToken ct = default)
    {
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        string? userId = null;

        // Try to get user ID from session cookie
        var sessionId = Request.Cookies[SessionCookieName];
        if (!string.IsNullOrEmpty(sessionId))
        {
            var session = await _sessionService.GetActiveSessionAsync(sessionId, ct);
            if (session != null)
            {
                userId = session.UserId;
            }
        }

        // Fall back to Bearer token
        if (userId == null)
        {
            var authHeader = Request.Headers.Authorization.ToString();
            if (!string.IsNullOrEmpty(authHeader) && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                var token = authHeader["Bearer ".Length..].Trim();
                try
                {
                    var handler = new JwtSecurityTokenHandler();
                    if (handler.CanReadToken(token))
                    {
                        var jwt = handler.ReadJwtToken(token);
                        userId = jwt.Claims.FirstOrDefault(c => c.Type == JwtRegisteredClaimNames.Sub)?.Value;
                    }
                }
                catch
                {
                    // Ignore token parse errors
                }
            }
        }

        if (userId != null)
        {
            await _sessionService.InvalidateAllUserSessionsAsync(userId, ct);

            await _auditLogger.LogAsync(new AuditEvent(
                EventType: "logout",
                UserId: userId,
                ClientId: null,
                IpAddress: ipAddress,
                Details: "Global logout — all sessions invalidated",
                Timestamp: DateTimeOffset.UtcNow
            ), ct);
        }

        // Clear session cookie
        Response.Cookies.Delete(SessionCookieName);

        return Ok(new { message = "Logged out successfully" });
    }
}
