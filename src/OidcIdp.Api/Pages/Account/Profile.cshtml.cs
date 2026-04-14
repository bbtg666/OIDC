using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;

namespace OidcIdp.Api.Pages;

/// <summary>
/// Profile page — view and update personal information.
/// Requirements: 11.1, 11.2, 11.3, 11.4, 11.5
/// </summary>
public class ProfileModel : PageModel
{
    private readonly ISessionService _sessionService;
    private readonly IUserService _userService;
    private readonly IAuditLogger _auditLogger;
    private const string SessionCookieName = "oidc_session";

    public ProfileModel(
        ISessionService sessionService,
        IUserService userService,
        IAuditLogger auditLogger)
    {
        _sessionService = sessionService;
        _userService = userService;
        _auditLogger = auditLogger;
    }

    public UserProfileResult? Profile { get; set; }
    public Session? CurrentSession { get; set; }
    public string? SuccessMessage { get; set; }
    public string? ErrorMessage { get; set; }

    [BindProperty] public string? GivenName { get; set; }
    [BindProperty] public string? FamilyName { get; set; }
    [BindProperty] public string? PictureUrl { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct = default)
    {
        var sessionId = Request.Cookies[SessionCookieName];
        if (string.IsNullOrEmpty(sessionId))
            return Redirect("/Login");

        CurrentSession = await _sessionService.GetActiveSessionAsync(sessionId, ct);
        if (CurrentSession == null)
            return Redirect("/Login");

        if (!Guid.TryParse(CurrentSession.UserId, out var userId))
            return Redirect("/Login");

        Profile = await _userService.GetProfileAsync(userId, ct);
        if (Profile == null)
            return Redirect("/Login");

        GivenName = Profile.GivenName;
        FamilyName = Profile.FamilyName;
        PictureUrl = Profile.PictureUrl;

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct = default)
    {
        var sessionId = Request.Cookies[SessionCookieName];
        if (string.IsNullOrEmpty(sessionId))
            return Redirect("/Login");

        CurrentSession = await _sessionService.GetActiveSessionAsync(sessionId, ct);
        if (CurrentSession == null)
            return Redirect("/Login");

        if (!Guid.TryParse(CurrentSession.UserId, out var userId))
            return Redirect("/Login");

        Profile = await _userService.GetProfileAsync(userId, ct);
        if (Profile == null)
            return Redirect("/Login");

        var request = new UpdateProfileRequest(
            GivenName: GivenName,
            FamilyName: FamilyName,
            PictureUrl: PictureUrl
        );

        var success = await _userService.UpdateProfileAsync(userId, request, ct);

        if (success)
        {
            Profile = await _userService.GetProfileAsync(userId, ct);
            SuccessMessage = "Thông tin cá nhân đã được cập nhật thành công.";
        }
        else
        {
            ErrorMessage = "Không thể cập nhật thông tin. Vui lòng thử lại.";
        }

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
                    Details: "User logged out from Profile page (global logout)",
                    Timestamp: DateTimeOffset.UtcNow
                ), ct);
            }
        }

        Response.Cookies.Delete(SessionCookieName);
        return Redirect("/Login");
    }
}
