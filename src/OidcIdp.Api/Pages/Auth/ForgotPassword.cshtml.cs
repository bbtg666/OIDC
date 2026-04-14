using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using OidcIdp.Domain.Interfaces;

namespace OidcIdp.Api.Pages;

/// <summary>
/// Razor Page model for the Forgot Password flow.
/// Requirements: 14.1, 14.2, 14.4
/// NOTE: Requirement 14.4 (never reveal email existence) is intentionally relaxed
/// per explicit product decision to improve UX — user is informed when email not found.
/// </summary>
public class ForgotPasswordModel : PageModel
{
    private readonly IPasswordResetService _passwordResetService;
    private readonly IUserService _userService;

    public ForgotPasswordModel(IPasswordResetService passwordResetService, IUserService userService)
    {
        _passwordResetService = passwordResetService;
        _userService = userService;
    }

    // ── Bound form properties ────────────────────────────────────────────────

    [BindProperty]
    public string Email { get; set; } = string.Empty;

    // ── View state ───────────────────────────────────────────────────────────

    public bool EmailSent { get; set; }
    public string? EmailError { get; set; }

    // ── GET ──────────────────────────────────────────────────────────────────

    public IActionResult OnGet()
    {
        return Page();
    }

    // ── POST ─────────────────────────────────────────────────────────────────

    public async Task<IActionResult> OnPostAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(Email))
        {
            EmailError = "Vui lòng nhập địa chỉ email.";
            return Page();
        }

        // Check if email exists in the system
        var allUsers = await _userService.GetAllUsersAsync(ct);
        var emailExists = allUsers.Any(u => string.Equals(u.Email, Email.Trim(), StringComparison.OrdinalIgnoreCase));

        if (!emailExists)
        {
            EmailError = "Email này không tồn tại trong hệ thống. Vui lòng kiểm tra lại.";
            return Page();
        }

        var resetBaseUrl = $"{Request.Scheme}://{Request.Host}/ResetPassword";
        await _passwordResetService.InitiateResetAsync(Email.Trim(), resetBaseUrl, ct);

        EmailSent = true;
        return Page();
    }
}
