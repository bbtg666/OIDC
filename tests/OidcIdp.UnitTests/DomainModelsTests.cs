using OidcIdp.Domain.Models;

namespace OidcIdp.UnitTests;

/// <summary>
/// Tests for new domain model records introduced in Task 24.
/// Validates construction, property access, and record equality semantics.
/// </summary>
public class DomainModelsTests
{
    // ── UserProfileResult ────────────────────────────────────────────────────

    [Fact]
    public void UserProfileResult_ShouldStoreAllProperties()
    {
        var userId = Guid.NewGuid();
        var roles = new List<string> { "admin", "user" };
        var createdAt = DateTimeOffset.UtcNow.AddDays(-30);
        var updatedAt = DateTimeOffset.UtcNow;

        var result = new UserProfileResult(
            UserId: userId,
            Username: "alice",
            Email: "alice@example.com",
            EmailVerified: true,
            GivenName: "Alice",
            FamilyName: "Smith",
            PictureUrl: "https://example.com/pic.jpg",
            Roles: roles,
            CreatedAt: createdAt,
            UpdatedAt: updatedAt
        );

        Assert.Equal(userId, result.UserId);
        Assert.Equal("alice", result.Username);
        Assert.Equal("alice@example.com", result.Email);
        Assert.True(result.EmailVerified);
        Assert.Equal("Alice", result.GivenName);
        Assert.Equal("Smith", result.FamilyName);
        Assert.Equal("https://example.com/pic.jpg", result.PictureUrl);
        Assert.Equal(roles, result.Roles);
        Assert.Equal(createdAt, result.CreatedAt);
        Assert.Equal(updatedAt, result.UpdatedAt);
    }

    [Fact]
    public void UserProfileResult_NullableFieldsCanBeNull()
    {
        var result = new UserProfileResult(
            UserId: Guid.NewGuid(),
            Username: "bob",
            Email: "bob@example.com",
            EmailVerified: false,
            GivenName: null,
            FamilyName: null,
            PictureUrl: null,
            Roles: new List<string>(),
            CreatedAt: DateTimeOffset.UtcNow,
            UpdatedAt: DateTimeOffset.UtcNow
        );

        Assert.Null(result.GivenName);
        Assert.Null(result.FamilyName);
        Assert.Null(result.PictureUrl);
    }

    [Fact]
    public void UserProfileResult_RecordEquality_SameValues_AreEqual()
    {
        var userId = Guid.NewGuid();
        var roles = new List<string> { "user" };
        var ts = DateTimeOffset.UtcNow;

        var a = new UserProfileResult(userId, "alice", "alice@example.com", true, "Alice", "Smith", null, roles, ts, ts);
        var b = new UserProfileResult(userId, "alice", "alice@example.com", true, "Alice", "Smith", null, roles, ts, ts);

        Assert.Equal(a, b);
    }

    // ── UpdateProfileRequest ─────────────────────────────────────────────────

    [Fact]
    public void UpdateProfileRequest_ShouldStoreAllProperties()
    {
        var req = new UpdateProfileRequest(
            GivenName: "Alice",
            FamilyName: "Smith",
            PictureUrl: "https://example.com/pic.jpg"
        );

        Assert.Equal("Alice", req.GivenName);
        Assert.Equal("Smith", req.FamilyName);
        Assert.Equal("https://example.com/pic.jpg", req.PictureUrl);
    }

    [Fact]
    public void UpdateProfileRequest_AllFieldsCanBeNull()
    {
        var req = new UpdateProfileRequest(null, null, null);

        Assert.Null(req.GivenName);
        Assert.Null(req.FamilyName);
        Assert.Null(req.PictureUrl);
    }

    // ── UserListItem ─────────────────────────────────────────────────────────

    [Fact]
    public void UserListItem_ShouldStoreAllProperties()
    {
        var userId = Guid.NewGuid();
        var roles = new List<string> { "admin" };
        var createdAt = DateTimeOffset.UtcNow;

        var item = new UserListItem(
            UserId: userId,
            Username: "alice",
            Email: "alice@example.com",
            EmailVerified: true,
            GivenName: "Alice",
            FamilyName: "Smith",
            PictureUrl: null,
            Roles: roles,
            IsActive: true,
            CreatedAt: createdAt
        );

        Assert.Equal(userId, item.UserId);
        Assert.Equal("alice", item.Username);
        Assert.Equal("alice@example.com", item.Email);
        Assert.True(item.EmailVerified);
        Assert.Equal("Alice", item.GivenName);
        Assert.Equal("Smith", item.FamilyName);
        Assert.Null(item.PictureUrl);
        Assert.Equal(roles, item.Roles);
        Assert.True(item.IsActive);
        Assert.Equal(createdAt, item.CreatedAt);
    }

    [Fact]
    public void UserListItem_InactiveUser_IsActiveFalse()
    {
        var item = new UserListItem(
            Guid.NewGuid(), "bob", "bob@example.com", false,
            null, null, null, new List<string> { "user" }, false, DateTimeOffset.UtcNow
        );

        Assert.False(item.IsActive);
    }

    // ── RegisterRequest ──────────────────────────────────────────────────────

    [Fact]
    public void RegisterRequest_ShouldStoreAllProperties()
    {
        var req = new RegisterRequest(
            Username: "newuser",
            Email: "new@example.com",
            Password: "SecurePass123!",
            ConfirmPassword: "SecurePass123!",
            GivenName: "New",
            FamilyName: "User"
        );

        Assert.Equal("newuser", req.Username);
        Assert.Equal("new@example.com", req.Email);
        Assert.Equal("SecurePass123!", req.Password);
        Assert.Equal("SecurePass123!", req.ConfirmPassword);
        Assert.Equal("New", req.GivenName);
        Assert.Equal("User", req.FamilyName);
    }

    [Fact]
    public void RegisterRequest_OptionalNameFieldsCanBeNull()
    {
        var req = new RegisterRequest("user2", "user2@example.com", "pass", "pass", null, null);

        Assert.Null(req.GivenName);
        Assert.Null(req.FamilyName);
    }

    // ── RegistrationResult ───────────────────────────────────────────────────

    [Fact]
    public void RegistrationResult_Success_HasUserId()
    {
        var userId = Guid.NewGuid();
        var result = new RegistrationResult(true, userId, null, null);

        Assert.True(result.Success);
        Assert.Equal(userId, result.UserId);
        Assert.Null(result.Error);
        Assert.Null(result.ErrorDescription);
    }

    [Fact]
    public void RegistrationResult_Failure_UsernameTaken()
    {
        var result = new RegistrationResult(false, null, "username_taken", "Username is already taken.");

        Assert.False(result.Success);
        Assert.Null(result.UserId);
        Assert.Equal("username_taken", result.Error);
        Assert.Equal("Username is already taken.", result.ErrorDescription);
    }

    [Theory]
    [InlineData("username_taken")]
    [InlineData("email_taken")]
    [InlineData("password_mismatch")]
    [InlineData("validation_error")]
    public void RegistrationResult_KnownErrorCodes_AreRepresentable(string errorCode)
    {
        var result = new RegistrationResult(false, null, errorCode, "Some description");

        Assert.Equal(errorCode, result.Error);
    }

    // ── ResetPasswordResult ──────────────────────────────────────────────────

    [Fact]
    public void ResetPasswordResult_Success_HasNoError()
    {
        var result = new ResetPasswordResult(true, null, null);

        Assert.True(result.Success);
        Assert.Null(result.Error);
        Assert.Null(result.ErrorDescription);
    }

    [Fact]
    public void ResetPasswordResult_Failure_HasErrorDetails()
    {
        var result = new ResetPasswordResult(false, "invalid_token", "Token has expired or does not exist.");

        Assert.False(result.Success);
        Assert.Equal("invalid_token", result.Error);
        Assert.Equal("Token has expired or does not exist.", result.ErrorDescription);
    }

    [Fact]
    public void ResetPasswordResult_PasswordMismatch_HasErrorDetails()
    {
        var result = new ResetPasswordResult(false, "password_mismatch", "Passwords do not match.");

        Assert.False(result.Success);
        Assert.Equal("password_mismatch", result.Error);
    }
}
