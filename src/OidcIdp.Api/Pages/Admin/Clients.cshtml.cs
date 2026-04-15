using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Data.Entities;

namespace OidcIdp.Api.Pages.Admin;

/// <summary>
/// Admin Clients management page — list all clients, toggle active, update scopes/redirect URIs, delete.
/// Requirements: 12.5, 12.6, 12.7
/// </summary>
public class ClientsModel : PageModel
{
    private readonly ISessionService _sessionService;
    private readonly IUserService _userService;
    private readonly OidcDbContext _context;
    private const string SessionCookieName = "oidc_session";

    public ClientsModel(ISessionService sessionService, IUserService userService, OidcDbContext context)
    {
        _sessionService = sessionService;
        _userService = userService;
        _context = context;
    }

    // ── View data ────────────────────────────────────────────────────────────

    public IReadOnlyList<ClientEntity> Clients { get; set; } = Array.Empty<ClientEntity>();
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

    /// <summary>Requirements: 12.5, 12.7</summary>
    public async Task<IActionResult> OnGetAsync(CancellationToken ct = default)
    {
        var adminId = await GetAdminUserIdAsync(ct);
        if (adminId == null)
            return Redirect("/Profile");

        Clients = await _context.Clients
            .OrderBy(c => c.ClientName)
            .ToListAsync(ct);

        if (TempData != null)
        {
            SuccessMessage = TempData["SuccessMessage"] as string;
            ErrorMessage = TempData["ErrorMessage"] as string;
        }

        return Page();
    }

    // ── POST — toggle active ──────────────────────────────────────────────────

    /// <summary>Requirements: 12.6</summary>
    public async Task<IActionResult> OnPostToggleActiveAsync(
        Guid clientDbId, bool isActive, CancellationToken ct = default)
    {
        var adminId = await GetAdminUserIdAsync(ct);
        if (adminId == null)
            return Redirect("/Profile");

        var client = await _context.Clients.FindAsync(new object[] { clientDbId }, ct);
        if (client != null)
        {
            client.IsActive = isActive;
            await _context.SaveChangesAsync(ct);
        }

        return RedirectToPage();
    }

    // ── POST — update scopes ──────────────────────────────────────────────────

    /// <summary>Requirements: 12.6</summary>
    public async Task<IActionResult> OnPostUpdateScopesAsync(
        Guid clientDbId, string allowedScopes, CancellationToken ct = default)
    {
        var adminId = await GetAdminUserIdAsync(ct);
        if (adminId == null)
            return Redirect("/Profile");

        var client = await _context.Clients.FindAsync(new object[] { clientDbId }, ct);
        if (client != null)
        {
            client.AllowedScopes = allowedScopes.Split(',',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            await _context.SaveChangesAsync(ct);
        }

        return RedirectToPage();
    }

    // ── POST — update redirect URIs ───────────────────────────────────────────

    /// <summary>Requirements: 12.6</summary>
    public async Task<IActionResult> OnPostUpdateRedirectUrisAsync(
        Guid clientDbId, string redirectUris, CancellationToken ct = default)
    {
        var adminId = await GetAdminUserIdAsync(ct);
        if (adminId == null)
            return Redirect("/Profile");

        var client = await _context.Clients.FindAsync(new object[] { clientDbId }, ct);
        if (client != null)
        {
            client.RedirectUris = redirectUris.Split('\n',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            await _context.SaveChangesAsync(ct);
        }

        return RedirectToPage();
    }

    // ── POST — toggle require consent ────────────────────────────────────────

    /// <summary>Requirements: 8.1, 8.2</summary>
    public async Task<IActionResult> OnPostToggleRequireConsentAsync(
        Guid clientDbId, bool requireConsent, CancellationToken ct = default)
    {
        var adminId = await GetAdminUserIdAsync(ct);
        if (adminId == null)
            return Redirect("/Profile");

        var client = await _context.Clients.FindAsync(new object[] { clientDbId }, ct);
        if (client == null)
            return RedirectToPage();

        client.RequireConsent = requireConsent;
        await _context.SaveChangesAsync(ct);

        TempData["SuccessMessage"] = $"Đã cập nhật consent cho client \"{client.ClientName}\".";
        return RedirectToPage();
    }

    // ── POST — delete client ──────────────────────────────────────────────────

    /// <summary>Requirements: 12.6</summary>
    public async Task<IActionResult> OnPostDeleteAsync(
        Guid clientDbId, CancellationToken ct = default)
    {
        var adminId = await GetAdminUserIdAsync(ct);
        if (adminId == null)
            return Redirect("/Profile");

        var client = await _context.Clients.FindAsync(new object[] { clientDbId }, ct);
        if (client != null)
        {
            _context.Clients.Remove(client);
            await _context.SaveChangesAsync(ct);
        }

        return RedirectToPage();
    }
}
