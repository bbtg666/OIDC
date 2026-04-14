using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;

namespace OidcIdp.Api.Pages.Admin;

/// <summary>
/// Admin Users management page — list all users, toggle active, assign/remove roles, reset password.
/// Requirements: 12.3, 12.4, 12.7, 14.9
/// </summary>
public class UsersModel : PageModel
{
    private readonly ISessionService _sessionService;
    private readonly IUserService _userService;
    private const string SessionCookieName = "oidc_session";

    public UsersModel(ISessionService sessionService, IUserService userService)
    {
        _sessionService = sessionService;
        _userService = userService;
    }

    // ── View data ────────────────────────────────────────────────────────────

    public IReadOnlyList<UserListItem> Users { get; set; } = Array.Empty<UserListItem>();
    public string? SuccessMessage { get; set; }
    public string? ErrorMessage { get; set; }

    // ── Admin check helper ────────────────────────────────────────────────────

    /// <summary>
    /// Validates the session cookie and checks admin role.
    /// Returns the userId if admin, or null to trigger a redirect.
    /// </summary>
    private async Task<Guid?> GetAdminUserIdAsync(CancellationToken ct)
    {
        var sessionId = Request.Cookies[SessionCookieName];
        if (string.IsNullOrEmpty(sessionId)) return null;

        var session = await _sessionService.GetActiveSessionAsync(sessionId, ct);
        if (session == null) return null;

        if (!Guid.TryParse(session.UserId, out var userId)) return null;

        var isAdmin = await _userService.HasRoleAsync(userId, "admin", ct);
        if (!isAdmin) return null;

        return userId;
    }

    // ── GET ──────────────────────────────────────────────────────────────────

    /// <summary>Requirements: 12.3, 12.7</summary>
    public async Task<IActionResult> OnGetAsync(CancellationToken ct = default)
    {
        var adminId = await GetAdminUserIdAsync(ct);
        if (adminId == null)
            return Redirect("/Profile");

        Users = await _userService.GetAllUsersAsync(ct);
        return Page();
    }

    // ── POST — toggle active ──────────────────────────────────────────────────

    /// <summary>Requirements: 12.4</summary>
    public async Task<IActionResult> OnPostToggleActiveAsync(
        Guid userId, bool isActive, CancellationToken ct = default)
    {
        var adminId = await GetAdminUserIdAsync(ct);
        if (adminId == null)
            return Redirect("/Profile");

        await _userService.SetUserActiveAsync(userId, isActive, ct);
        return RedirectToPage();
    }

    // ── POST — assign role ────────────────────────────────────────────────────

    /// <summary>Requirements: 12.4</summary>
    public async Task<IActionResult> OnPostAssignRoleAsync(
        Guid userId, string roleName, CancellationToken ct = default)
    {
        var adminId = await GetAdminUserIdAsync(ct);
        if (adminId == null)
            return Redirect("/Profile");

        await _userService.AssignRoleAsync(userId, roleName, ct);
        return RedirectToPage();
    }

    // ── POST — remove role ────────────────────────────────────────────────────

    /// <summary>Requirements: 12.4</summary>
    public async Task<IActionResult> OnPostRemoveRoleAsync(
        Guid userId, string roleName, CancellationToken ct = default)
    {
        var adminId = await GetAdminUserIdAsync(ct);
        if (adminId == null)
            return Redirect("/Profile");

        await _userService.RemoveRoleAsync(userId, roleName, ct);
        return RedirectToPage();
    }

    // ── POST — admin reset password ───────────────────────────────────────────

    /// <summary>Requirements: 14.9</summary>
    public async Task<IActionResult> OnPostResetPasswordAsync(
        Guid userId, string newPassword, CancellationToken ct = default)
    {
        var adminId = await GetAdminUserIdAsync(ct);
        if (adminId == null)
            return Redirect("/Profile");

        await _userService.AdminResetPasswordAsync(userId, newPassword, ct);
        return RedirectToPage();
    }
}
