using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Moq;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Data.Entities;
using OidcIdp.Infrastructure.Services;
using OidcIdp.UnitTests.Helpers;

namespace OidcIdp.UnitTests;

public class PasswordResetServiceTests
{
    private static OidcDbContext CreateInMemoryDb(string dbName)
    {
        var options = new DbContextOptionsBuilder<OidcDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new OidcDbContext(options);
    }

    private static UserEntity CreateUser(string email = "test@unit.test")
    {
        return new UserEntity
        {
            Id = Guid.NewGuid(),
            Username = email.Split('@')[0],
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(UnitTestData.ValidPassword),
            IsActive = true
        };
    }

    // Helper: compute the token hash the same way the service does
    private static string ComputeTokenHash(string token)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    // Helper: seed a valid (unused, non-expired) reset token for a user and return the raw URL-safe token
    private static async Task<string> SeedValidResetToken(OidcDbContext db, Guid userId)
    {
        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var urlSafeToken = Uri.EscapeDataString(rawToken);
        var tokenHash = ComputeTokenHash(urlSafeToken);

        db.PasswordResets.Add(new PasswordResetEntity
        {
            UserId = userId,
            TokenHash = tokenHash,
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
            UsedAt = null
        });
        await db.SaveChangesAsync();
        return urlSafeToken;
    }

    // ─── InitiateReset ────────────────────────────────────────────────────────

    [Fact]
    public async Task InitiateReset_ValidEmail_SendsEmail()
    {
        // Arrange
        using var db = CreateInMemoryDb(nameof(InitiateReset_ValidEmail_SendsEmail));
        var user = CreateUser(UnitTestData.AdminEmail);
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var mockEmailService = new Mock<IEmailService>();
        var service = new PasswordResetService(db, mockEmailService.Object);

        // Act
        await service.InitiateResetAsync(UnitTestData.AdminEmail, "https://example.com/ResetPassword");

        // Assert
        mockEmailService.Verify(
            e => e.SendEmailAsync(
                UnitTestData.AdminEmail,
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task InitiateReset_UnknownEmail_DoesNotSendEmail()
    {
        // Arrange
        using var db = CreateInMemoryDb(nameof(InitiateReset_UnknownEmail_DoesNotSendEmail));
        var mockEmailService = new Mock<IEmailService>();
        var service = new PasswordResetService(db, mockEmailService.Object);

        // Act — should complete without throwing
        await service.InitiateResetAsync("unknown@example.com", "https://example.com/ResetPassword");

        // Assert — no email sent
        mockEmailService.Verify(
            e => e.SendEmailAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task InitiateReset_CreatesPasswordResetRecord()
    {
        // Arrange
        using var db = CreateInMemoryDb(nameof(InitiateReset_CreatesPasswordResetRecord));
        var user = CreateUser(UnitTestData.AdminEmail);
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var mockEmailService = new Mock<IEmailService>();
        var service = new PasswordResetService(db, mockEmailService.Object);

        // Act
        await service.InitiateResetAsync(UnitTestData.AdminEmail, "https://example.com/ResetPassword");

        // Assert
        var resetRecord = await db.PasswordResets.FirstOrDefaultAsync(p => p.UserId == user.Id);
        Assert.NotNull(resetRecord);
        Assert.Null(resetRecord.UsedAt);
        Assert.True(resetRecord.ExpiresAt > DateTimeOffset.UtcNow);
        Assert.False(string.IsNullOrEmpty(resetRecord.TokenHash));
    }

    // ─── ValidateToken ────────────────────────────────────────────────────────

    [Fact]
    public async Task ValidateToken_ValidToken_ReturnsUserId()
    {
        // Arrange
        using var db = CreateInMemoryDb(nameof(ValidateToken_ValidToken_ReturnsUserId));
        var user = CreateUser();
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var token = await SeedValidResetToken(db, user.Id);

        var mockEmailService = new Mock<IEmailService>();
        var service = new PasswordResetService(db, mockEmailService.Object);

        // Act
        var result = await service.ValidateTokenAsync(token);

        // Assert
        Assert.Equal(user.Id, result);
    }

    [Fact]
    public async Task ValidateToken_ExpiredToken_ReturnsNull()
    {
        // Arrange
        using var db = CreateInMemoryDb(nameof(ValidateToken_ExpiredToken_ReturnsNull));
        var user = CreateUser();
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var urlSafeToken = Uri.EscapeDataString(rawToken);
        var tokenHash = ComputeTokenHash(urlSafeToken);

        db.PasswordResets.Add(new PasswordResetEntity
        {
            UserId = user.Id,
            TokenHash = tokenHash,
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(-1), // already expired
            UsedAt = null
        });
        await db.SaveChangesAsync();

        var mockEmailService = new Mock<IEmailService>();
        var service = new PasswordResetService(db, mockEmailService.Object);

        // Act
        var result = await service.ValidateTokenAsync(urlSafeToken);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task ValidateToken_UsedToken_ReturnsNull()
    {
        // Arrange
        using var db = CreateInMemoryDb(nameof(ValidateToken_UsedToken_ReturnsNull));
        var user = CreateUser();
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var urlSafeToken = Uri.EscapeDataString(rawToken);
        var tokenHash = ComputeTokenHash(urlSafeToken);

        db.PasswordResets.Add(new PasswordResetEntity
        {
            UserId = user.Id,
            TokenHash = tokenHash,
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
            UsedAt = DateTimeOffset.UtcNow.AddMinutes(-5) // already used
        });
        await db.SaveChangesAsync();

        var mockEmailService = new Mock<IEmailService>();
        var service = new PasswordResetService(db, mockEmailService.Object);

        // Act
        var result = await service.ValidateTokenAsync(urlSafeToken);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task ValidateToken_InvalidToken_ReturnsNull()
    {
        // Arrange
        using var db = CreateInMemoryDb(nameof(ValidateToken_InvalidToken_ReturnsNull));
        var mockEmailService = new Mock<IEmailService>();
        var service = new PasswordResetService(db, mockEmailService.Object);

        // Act
        var result = await service.ValidateTokenAsync("completely-invalid-token");

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task ValidateToken_OneTimeUse_SecondCallReturnsNull()
    {
        // Arrange — Requirement 14.6: token is one-time use
        using var db = CreateInMemoryDb(nameof(ValidateToken_OneTimeUse_SecondCallReturnsNull));
        var user = CreateUser();
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var token = await SeedValidResetToken(db, user.Id);

        var mockEmailService = new Mock<IEmailService>();
        var service = new PasswordResetService(db, mockEmailService.Object);

        // First call — should succeed and mark token as used
        var firstResult = await service.ResetPasswordAsync(token, "NewPassword1!", "NewPassword1!");
        Assert.True(firstResult.Success);

        // Second call to ValidateTokenAsync — token is now used, must return null
        var secondValidate = await service.ValidateTokenAsync(token);
        Assert.Null(secondValidate);
    }

    // ─── ResetPassword ────────────────────────────────────────────────────────

    [Fact]
    public async Task ResetPassword_ValidToken_UpdatesPassword()
    {
        // Arrange
        using var db = CreateInMemoryDb(nameof(ResetPassword_ValidToken_UpdatesPassword));
        var user = CreateUser();
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var token = await SeedValidResetToken(db, user.Id);

        var mockEmailService = new Mock<IEmailService>();
        var service = new PasswordResetService(db, mockEmailService.Object);

        // Act
        var result = await service.ResetPasswordAsync(token, "NewPassword1!", "NewPassword1!");

        // Assert
        Assert.True(result.Success);
        Assert.Null(result.Error);

        var updatedUser = await db.Users.FindAsync(user.Id);
        Assert.NotNull(updatedUser);
        Assert.True(BCrypt.Net.BCrypt.Verify("NewPassword1!", updatedUser.PasswordHash));
    }

    [Fact]
    public async Task ResetPassword_InvalidToken_ReturnsError()
    {
        // Arrange
        using var db = CreateInMemoryDb(nameof(ResetPassword_InvalidToken_ReturnsError));
        var mockEmailService = new Mock<IEmailService>();
        var service = new PasswordResetService(db, mockEmailService.Object);

        // Act
        var result = await service.ResetPasswordAsync("bad-token", "NewPassword1!", "NewPassword1!");

        // Assert
        Assert.False(result.Success);
        Assert.Equal("invalid_token", result.Error);
    }

    [Fact]
    public async Task ResetPassword_PasswordMismatch_ReturnsError()
    {
        // Arrange
        using var db = CreateInMemoryDb(nameof(ResetPassword_PasswordMismatch_ReturnsError));
        var user = CreateUser();
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var token = await SeedValidResetToken(db, user.Id);

        var mockEmailService = new Mock<IEmailService>();
        var service = new PasswordResetService(db, mockEmailService.Object);

        // Act
        var result = await service.ResetPasswordAsync(token, "NewPassword1!", "DifferentPassword!");

        // Assert
        Assert.False(result.Success);
        Assert.Equal("password_mismatch", result.Error);
    }

    [Fact]
    public async Task ResetPassword_PasswordTooShort_ReturnsError()
    {
        // Arrange
        using var db = CreateInMemoryDb(nameof(ResetPassword_PasswordTooShort_ReturnsError));
        var user = CreateUser();
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var token = await SeedValidResetToken(db, user.Id);

        var mockEmailService = new Mock<IEmailService>();
        var service = new PasswordResetService(db, mockEmailService.Object);

        // Act
        var result = await service.ResetPasswordAsync(token, "short", "short");

        // Assert
        Assert.False(result.Success);
        Assert.Equal("validation_error", result.Error);
    }

    [Fact]
    public async Task ResetPassword_TokenMarkedAsUsed_AfterReset()
    {
        // Arrange
        using var db = CreateInMemoryDb(nameof(ResetPassword_TokenMarkedAsUsed_AfterReset));
        var user = CreateUser();
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var token = await SeedValidResetToken(db, user.Id);

        var mockEmailService = new Mock<IEmailService>();
        var service = new PasswordResetService(db, mockEmailService.Object);

        // Act
        var result = await service.ResetPasswordAsync(token, "NewPassword1!", "NewPassword1!");

        // Assert — token is now marked as used
        Assert.True(result.Success);

        var tokenHash = ComputeTokenHash(token);
        var resetRecord = await db.PasswordResets.FirstOrDefaultAsync(p => p.TokenHash == tokenHash);
        Assert.NotNull(resetRecord);
        Assert.NotNull(resetRecord.UsedAt);

        // Attempting to use the same token again should fail
        var secondResult = await service.ResetPasswordAsync(token, "AnotherPassword1!", "AnotherPassword1!");
        Assert.False(secondResult.Success);
        Assert.Equal("invalid_token", secondResult.Error);
    }
}
