using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;

namespace OidcIdp.Api.Pages;

/// <summary>
/// Razor Page model for user self-registration.
/// Requirements: 13.1, 13.2, 13.3, 13.4, 13.5
/// </summary>
public class RegisterModel : PageModel
{
    private readonly IRegistrationService _registrationService;

    public RegisterModel(IRegistrationService registrationService)
    {
        _registrationService = registrationService;
    }

    // ── Bound form properties ────────────────────────────────────────────────

    [BindProperty]
    public string Username { get; set; } = string.Empty;

    [BindProperty]
    public string Email { get; set; } = string.Empty;

    [BindProperty]
    public string Password { get; set; } = string.Empty;

    [BindProperty]
    public string ConfirmPassword { get; set; } = string.Empty;

    [BindProperty]
    public string? GivenName { get; set; }

    [BindProperty]
    public string? FamilyName { get; set; }

    // ── Per-field error messages ─────────────────────────────────────────────

    public string? UsernameError { get; set; }
    public string? EmailError { get; set; }
    public string? PasswordError { get; set; }
    public string? ConfirmPasswordError { get; set; }
    public string? GeneralError { get; set; }

    // ── GET ──────────────────────────────────────────────────────────────────

    public IActionResult OnGet()
    {
        return Page();
    }

    // ── POST ─────────────────────────────────────────────────────────────────

    public async Task<IActionResult> OnPostAsync(CancellationToken ct = default)
    {
        var request = new RegisterRequest(
            Username: Username,
            Email: Email,
            Password: Password,
            ConfirmPassword: ConfirmPassword,
            GivenName: GivenName,
            FamilyName: FamilyName
        );

        var result = await _registrationService.RegisterAsync(request, ct);

        if (result.Success)
        {
            // Requirement 13.4: redirect to /Login with success flag
            return Redirect("/Login?registered=true");
        }

        // Requirement 13.3: show per-field errors
        MapError(result);
        return Page();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private void MapError(RegistrationResult result)
    {
        switch (result.Error)
        {
            case "username_taken":
                UsernameError = "Tên đăng nhập đã được sử dụng.";
                break;
            case "email_taken":
                EmailError = "Email đã được đăng ký.";
                break;
            case "password_mismatch":
                ConfirmPasswordError = "Mật khẩu xác nhận không khớp.";
                break;
            case "validation_error":
                PasswordError = result.ErrorDescription;
                break;
            default:
                GeneralError = result.ErrorDescription ?? "Đã xảy ra lỗi. Vui lòng thử lại.";
                break;
        }
    }
}
