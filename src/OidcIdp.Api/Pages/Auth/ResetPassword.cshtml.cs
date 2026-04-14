using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using OidcIdp.Domain.Interfaces;

namespace OidcIdp.Api.Pages;

/// <summary>
/// Razor Page model for the Reset Password flow.
/// Requirements: 14.5, 14.6, 14.7
/// </summary>
public class ResetPasswordModel : PageModel
{
    private readonly IPasswordResetService _passwordResetService;

    public ResetPasswordModel(IPasswordResetService passwordResetService)
    {
        _passwordResetService = passwordResetService;
    }

    // ── Bound form properties ────────────────────────────────────────────────

    /// <summary>SupportsGet = true so the token from the query string is bound on GET.</summary>
    [BindProperty(SupportsGet = true)]
    public string Token { get; set; } = string.Empty;

    [BindProperty]
    public string NewPassword { get; set; } = string.Empty;

    [BindProperty]
    public string ConfirmPassword { get; set; } = string.Empty;

    // ── View state ───────────────────────────────────────────────────────────

    /// <summary>
    /// When true, the view shows an error message instead of the form.
    /// Requirement 14.7: invalid/expired token → show error + link to /ForgotPassword.
    /// </summary>
    public bool TokenInvalid { get; set; }

    // ── Per-field error messages ─────────────────────────────────────────────

    public string? NewPasswordError { get; set; }
    public string? ConfirmPasswordError { get; set; }
    public string? GeneralError { get; set; }

    // ── GET ──────────────────────────────────────────────────────────────────

    public async Task<IActionResult> OnGetAsync(CancellationToken ct = default)
    {
        // Requirement 14.7: empty token → treat as invalid
        if (string.IsNullOrWhiteSpace(Token))
        {
            TokenInvalid = true;
            return Page();
        }

        // Requirement 14.5: validate token; null means invalid or expired
        var userId = await _passwordResetService.ValidateTokenAsync(Token, ct);
        if (userId is null)
        {
            TokenInvalid = true;
        }

        return Page();
    }

    // ── POST ─────────────────────────────────────────────────────────────────

    public async Task<IActionResult> OnPostAsync(CancellationToken ct = default)
    {
        var result = await _passwordResetService.ResetPasswordAsync(Token, NewPassword, ConfirmPassword, ct);

        if (result.Success)
        {
            // Requirement 14.6: redirect to /Login with reset flag on success
            return Redirect("/Login?reset=true");
        }

        // Map errors to per-field messages
        MapError(result.Error, result.ErrorDescription);
        return Page();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private void MapError(string? error, string? description)
    {
        switch (error)
        {
            case "invalid_token":
                GeneralError = "Link đặt lại mật khẩu không hợp lệ hoặc đã hết hạn.";
                break;
            case "password_mismatch":
                ConfirmPasswordError = "Mật khẩu xác nhận không khớp.";
                break;
            case "validation_error":
                NewPasswordError = description;
                break;
            default:
                GeneralError = description ?? "Đã xảy ra lỗi. Vui lòng thử lại.";
                break;
        }
    }
}
