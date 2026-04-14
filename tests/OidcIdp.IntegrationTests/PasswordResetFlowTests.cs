using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Services;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace OidcIdp.IntegrationTests;

/// <summary>
/// Integration tests for the password reset flow:
/// initiate reset → validate token → reset password → login with new password.
/// Validates Requirements 14.2, 14.5, 14.6
/// </summary>
public class PasswordResetFlowTests : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private RedisContainer? _redis;
    private OidcDbContext? _db;
    private StackExchange.Redis.IConnectionMultiplexer? _redisConn;

    private IPasswordResetService? _passwordResetService;
    private ICredentialValidator? _credentialValidator;
    private Mock<IEmailService>? _mockEmailService;
    private string? _capturedEmailBody;

    public async Task InitializeAsync()
    {
        _postgres = TestcontainersConfiguration.CreatePostgresBuilder().Build();
        _redis = TestcontainersConfiguration.CreateRedisBuilder().Build();

        await _postgres.StartAsync();
        await _redis.StartAsync();

        var options = new DbContextOptionsBuilder<OidcDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

        _db = new OidcDbContext(options);
        await _db.Database.MigrateAsync();
        await DatabaseSeeder.SeedAsync(_db);

        _redisConn = StackExchange.Redis.ConnectionMultiplexer.Connect(_redis.GetConnectionString());

        // Mock IEmailService to capture the reset link
        _mockEmailService = new Mock<IEmailService>();
        _mockEmailService
            .Setup(e => e.SendEmailAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Callback<string, string, string, CancellationToken>((_, _, body, _) => _capturedEmailBody = body)
            .Returns(Task.CompletedTask);

        _passwordResetService = new PasswordResetService(_db, _mockEmailService.Object);
        _credentialValidator = new CredentialValidator(_db, _redisConn);
    }

    public async Task DisposeAsync()
    {
        if (_db != null) await _db.DisposeAsync();
        _redisConn?.Dispose();
        if (_postgres != null) await _postgres.DisposeAsync();
        if (_redis != null) await _redis.DisposeAsync();
    }

    private string ExtractTokenFromEmailBody(string body)
    {
        var match = System.Text.RegularExpressions.Regex.Match(body, @"token=([^""<\s]+)");
        Assert.True(match.Success, "Could not find token in email body");
        return Uri.UnescapeDataString(match.Groups[1].Value);
    }

    /// <summary>
    /// Requirement 14.2: InitiateResetAsync creates a token and sends an email with a reset link.
    /// </summary>
    [Fact]
    public async Task InitiateReset_SendsEmailWithResetLink()
    {
        await _passwordResetService!.InitiateResetAsync(
            email: TestCredentials.AdminEmail,
            resetBaseUrl: "https://localhost/ResetPassword"
        );

        _mockEmailService!.Verify(
            e => e.SendEmailAsync(
                TestCredentials.AdminEmail,
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Once);

        Assert.NotNull(_capturedEmailBody);
        Assert.Contains("token=", _capturedEmailBody);
        Assert.Contains("ResetPassword", _capturedEmailBody);
    }

    /// <summary>
    /// Requirement 14.2: InitiateReset for unknown email silently succeeds (no email sent).
    /// </summary>
    [Fact]
    public async Task InitiateReset_UnknownEmail_SilentlySucceeds()
    {
        await _passwordResetService!.InitiateResetAsync(
            email: "nobody@example.com",
            resetBaseUrl: "https://localhost/ResetPassword"
        );

        _mockEmailService!.Verify(
            e => e.SendEmailAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    /// <summary>
    /// Requirement 14.5: ValidateTokenAsync returns the userId for a valid token.
    /// </summary>
    [Fact]
    public async Task ValidateToken_WithValidToken_ReturnsUserId()
    {
        await _passwordResetService!.InitiateResetAsync(
            email: TestCredentials.AdminEmail,
            resetBaseUrl: "https://localhost/ResetPassword"
        );

        var token = ExtractTokenFromEmailBody(_capturedEmailBody!);

        var userId = await _passwordResetService.ValidateTokenAsync(token);

        Assert.NotNull(userId);
        Assert.NotEqual(Guid.Empty, userId!.Value);
    }

    /// <summary>
    /// Requirement 14.5: ValidateTokenAsync returns null for an invalid token.
    /// </summary>
    [Fact]
    public async Task ValidateToken_WithInvalidToken_ReturnsNull()
    {
        var userId = await _passwordResetService!.ValidateTokenAsync("totally-invalid-token");

        Assert.Null(userId);
    }

    /// <summary>
    /// Full flow: initiate reset → validate token → reset password → login with new password.
    /// Validates Requirements 14.2, 14.5, 14.6
    /// </summary>
    [Fact]
    public async Task FullFlow_PasswordReset_NewPasswordWorks_OldPasswordFails()
    {
        const string newPassword = "NewSecurePass99!";

        // 1. Verify old password works before reset
        var beforeReset = await _credentialValidator!.ValidateAsync(
            TestCredentials.AdminUsername, TestCredentials.UserPassword);
        Assert.True(beforeReset.IsValid, "Old password should work before reset");

        // 2. Initiate reset
        await _passwordResetService!.InitiateResetAsync(
            email: TestCredentials.AdminEmail,
            resetBaseUrl: "https://localhost/ResetPassword"
        );

        Assert.NotNull(_capturedEmailBody);
        var token = ExtractTokenFromEmailBody(_capturedEmailBody!);

        // 3. Validate token is valid
        var userId = await _passwordResetService.ValidateTokenAsync(token);
        Assert.NotNull(userId);

        // 4. Reset password
        var resetResult = await _passwordResetService.ResetPasswordAsync(
            token: token,
            newPassword: newPassword,
            confirmPassword: newPassword
        );

        Assert.True(resetResult.Success);
        Assert.Null(resetResult.Error);

        // 5. New password works
        var afterResetNew = await _credentialValidator.ValidateAsync(
            TestCredentials.AdminUsername, newPassword);
        Assert.True(afterResetNew.IsValid, "New password should work after reset");

        // 6. Old password no longer works
        var afterResetOld = await _credentialValidator.ValidateAsync(
            TestCredentials.AdminUsername, TestCredentials.UserPassword);
        Assert.False(afterResetOld.IsValid, "Old password should not work after reset");
    }

    /// <summary>
    /// Requirement 14.6: Token is one-time use — second reset attempt with same token fails.
    /// </summary>
    [Fact]
    public async Task ResetPassword_TokenIsOneTimeUse()
    {
        await _passwordResetService!.InitiateResetAsync(
            email: TestCredentials.RegularEmail,
            resetBaseUrl: "https://localhost/ResetPassword"
        );

        var token = ExtractTokenFromEmailBody(_capturedEmailBody!);

        var firstResult = await _passwordResetService.ResetPasswordAsync(
            token: token,
            newPassword: "FirstNewPass1!",
            confirmPassword: "FirstNewPass1!"
        );
        Assert.True(firstResult.Success);

        var secondResult = await _passwordResetService.ResetPasswordAsync(
            token: token,
            newPassword: "SecondNewPass1!",
            confirmPassword: "SecondNewPass1!"
        );
        Assert.False(secondResult.Success);
        Assert.Equal("invalid_token", secondResult.Error);
    }

    /// <summary>
    /// Requirement 14.6: ResetPassword with mismatched passwords fails.
    /// </summary>
    [Fact]
    public async Task ResetPassword_MismatchedPasswords_Fails()
    {
        await _passwordResetService!.InitiateResetAsync(
            email: TestCredentials.AdminEmail,
            resetBaseUrl: "https://localhost/ResetPassword"
        );

        var token = ExtractTokenFromEmailBody(_capturedEmailBody!);

        var result = await _passwordResetService.ResetPasswordAsync(
            token: token,
            newPassword: "NewPass1!",
            confirmPassword: "DifferentPass1!"
        );

        Assert.False(result.Success);
        Assert.Equal("password_mismatch", result.Error);
    }
}
