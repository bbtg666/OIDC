using OidcIdp.Domain.Models;

namespace OidcIdp.Domain.Interfaces;

public interface IPasswordResetService
{
    /// <summary>
    /// Initiates password reset — creates token, sends email.
    /// Always returns success (security best practice: don't reveal if email exists).
    /// </summary>
    Task InitiateResetAsync(string email, string resetBaseUrl, CancellationToken ct = default);

    /// <summary>
    /// Validates a reset token. Returns userId if valid, null if invalid/expired.
    /// </summary>
    Task<Guid?> ValidateTokenAsync(string token, CancellationToken ct = default);

    /// <summary>
    /// Resets password using a valid token.
    /// </summary>
    Task<ResetPasswordResult> ResetPasswordAsync(string token, string newPassword, string confirmPassword, CancellationToken ct = default);
}
