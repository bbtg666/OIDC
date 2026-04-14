using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Data.Entities;

namespace OidcIdp.Infrastructure.Services;

public class PasswordResetService : IPasswordResetService
{
    private readonly OidcDbContext _context;
    private readonly IEmailService _emailService;

    public PasswordResetService(OidcDbContext context, IEmailService emailService)
    {
        _context = context;
        _emailService = emailService;
    }

    public async Task InitiateResetAsync(string email, string resetBaseUrl, CancellationToken ct = default)
    {
        // Find user by email — if not found, return silently (security best practice)
        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Email == email, ct);

        if (user == null)
            return;

        // Generate random token and URL-encode it
        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var urlSafeToken = Uri.EscapeDataString(rawToken);

        // Hash token with SHA256 for storage
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(urlSafeToken))).ToLowerInvariant();

        // Save PasswordResetEntity
        var resetEntity = new PasswordResetEntity
        {
            UserId = user.Id,
            TokenHash = tokenHash,
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
            UsedAt = null
        };

        _context.PasswordResets.Add(resetEntity);
        await _context.SaveChangesAsync(ct);

        // Send email with reset link
        var resetLink = $"{resetBaseUrl}?token={urlSafeToken}";
        var subject = "Password Reset Request";
        var htmlBody = $"""
            <p>You requested a password reset. Click the link below to reset your password:</p>
            <p><a href="{resetLink}">{resetLink}</a></p>
            <p>This link will expire in 1 hour.</p>
            <p>If you did not request a password reset, please ignore this email.</p>
            """;

        await _emailService.SendEmailAsync(email, subject, htmlBody, ct);
    }

    public async Task<Guid?> ValidateTokenAsync(string token, CancellationToken ct = default)
    {
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
        var now = DateTimeOffset.UtcNow;

        var resetEntity = await _context.PasswordResets
            .FirstOrDefaultAsync(p =>
                p.TokenHash == tokenHash &&
                p.UsedAt == null &&
                p.ExpiresAt > now, ct);

        return resetEntity?.UserId;
    }

    public async Task<ResetPasswordResult> ResetPasswordAsync(
        string token, string newPassword, string confirmPassword, CancellationToken ct = default)
    {
        // Validate token
        var userId = await ValidateTokenAsync(token, ct);
        if (userId == null)
        {
            return new ResetPasswordResult(false, "invalid_token", "The reset token is invalid, expired, or has already been used.");
        }

        // Check passwords match
        if (newPassword != confirmPassword)
        {
            return new ResetPasswordResult(false, "password_mismatch", "The passwords do not match.");
        }

        // Check password length
        if (newPassword.Length < 8)
        {
            return new ResetPasswordResult(false, "validation_error", "Password must be at least 8 characters long.");
        }

        // Update user's password hash
        var user = await _context.Users.FindAsync(new object[] { userId.Value }, ct);
        if (user == null)
        {
            return new ResetPasswordResult(false, "invalid_token", "User not found.");
        }

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
        user.UpdatedAt = DateTimeOffset.UtcNow;

        // Mark token as used
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
        var resetEntity = await _context.PasswordResets
            .FirstOrDefaultAsync(p => p.TokenHash == tokenHash && p.UsedAt == null, ct);

        if (resetEntity != null)
        {
            resetEntity.UsedAt = DateTimeOffset.UtcNow;
        }

        await _context.SaveChangesAsync(ct);

        return new ResetPasswordResult(true, null, null);
    }
}
