using Microsoft.EntityFrameworkCore;
using Moq;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Data.Entities;
using OidcIdp.Infrastructure.Services;

namespace OidcIdp.UnitTests;

public class RegistrationServiceTests
{
    private static OidcDbContext CreateInMemoryDb(string dbName)
    {
        var options = new DbContextOptionsBuilder<OidcDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new OidcDbContext(options);
    }

    private static async Task SeedUserRoleAsync(OidcDbContext db)
    {
        db.Roles.Add(new RoleEntity { Id = Guid.NewGuid(), Name = "user" });
        await db.SaveChangesAsync();
    }

    private static RegisterRequest ValidRequest(
        string username = "newuser",
        string email = "newuser@example.com",
        string password = "SecurePass1",
        string? confirmPassword = null,
        string? givenName = "New",
        string? familyName = "User") =>
        new RegisterRequest(
            Username: username,
            Email: email,
            Password: password,
            ConfirmPassword: confirmPassword ?? password,
            GivenName: givenName,
            FamilyName: familyName
        );

    // -------------------------------------------------------------------------
    // 26.2.1 — Register_ValidRequest_CreatesUser
    // -------------------------------------------------------------------------
    [Fact]
    public async Task Register_ValidRequest_CreatesUser()
    {
        using var db = CreateInMemoryDb(nameof(Register_ValidRequest_CreatesUser));
        await SeedUserRoleAsync(db);

        var mockAuditLogger = new Mock<IAuditLogger>();
        var service = new RegistrationService(db, mockAuditLogger.Object);

        var result = await service.RegisterAsync(ValidRequest());

        Assert.True(result.Success);
        Assert.NotNull(result.UserId);
        Assert.Null(result.Error);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Username == "newuser");
        Assert.NotNull(user);

        // Password should be stored as a BCrypt hash, not plain text
        Assert.NotEqual("SecurePass1", user.PasswordHash);
        Assert.True(BCrypt.Net.BCrypt.Verify("SecurePass1", user.PasswordHash));
    }

    // -------------------------------------------------------------------------
    // 26.2.2 — Register_UsernameTaken_ReturnsError
    // -------------------------------------------------------------------------
    [Fact]
    public async Task Register_UsernameTaken_ReturnsError()
    {
        using var db = CreateInMemoryDb(nameof(Register_UsernameTaken_ReturnsError));
        await SeedUserRoleAsync(db);

        // Seed an existing user with the same username
        db.Users.Add(new UserEntity
        {
            Id = Guid.NewGuid(),
            Username = "existinguser",
            Email = "other@example.com",
            PasswordHash = "hash"
        });
        await db.SaveChangesAsync();

        var mockAuditLogger = new Mock<IAuditLogger>();
        var service = new RegistrationService(db, mockAuditLogger.Object);

        var result = await service.RegisterAsync(ValidRequest(username: "existinguser", email: "new@example.com"));

        Assert.False(result.Success);
        Assert.Equal("username_taken", result.Error);
        Assert.Null(result.UserId);
    }

    // -------------------------------------------------------------------------
    // 26.2.3 — Register_EmailTaken_ReturnsError
    // -------------------------------------------------------------------------
    [Fact]
    public async Task Register_EmailTaken_ReturnsError()
    {
        using var db = CreateInMemoryDb(nameof(Register_EmailTaken_ReturnsError));
        await SeedUserRoleAsync(db);

        // Seed an existing user with the same email
        db.Users.Add(new UserEntity
        {
            Id = Guid.NewGuid(),
            Username = "otheruser",
            Email = "taken@example.com",
            PasswordHash = "hash"
        });
        await db.SaveChangesAsync();

        var mockAuditLogger = new Mock<IAuditLogger>();
        var service = new RegistrationService(db, mockAuditLogger.Object);

        var result = await service.RegisterAsync(ValidRequest(username: "brandnew", email: "taken@example.com"));

        Assert.False(result.Success);
        Assert.Equal("email_taken", result.Error);
        Assert.Null(result.UserId);
    }

    // -------------------------------------------------------------------------
    // 26.2.4 — Register_PasswordTooShort_ReturnsValidationError
    // -------------------------------------------------------------------------
    [Fact]
    public async Task Register_PasswordTooShort_ReturnsValidationError()
    {
        using var db = CreateInMemoryDb(nameof(Register_PasswordTooShort_ReturnsValidationError));
        await SeedUserRoleAsync(db);

        var mockAuditLogger = new Mock<IAuditLogger>();
        var service = new RegistrationService(db, mockAuditLogger.Object);

        // Password with only 7 characters
        var result = await service.RegisterAsync(ValidRequest(password: "short1!", confirmPassword: "short1!"));

        Assert.False(result.Success);
        Assert.Equal("validation_error", result.Error);
        Assert.Null(result.UserId);
    }

    // -------------------------------------------------------------------------
    // 26.2.5 — Register_PasswordMismatch_ReturnsError
    // -------------------------------------------------------------------------
    [Fact]
    public async Task Register_PasswordMismatch_ReturnsError()
    {
        using var db = CreateInMemoryDb(nameof(Register_PasswordMismatch_ReturnsError));
        await SeedUserRoleAsync(db);

        var mockAuditLogger = new Mock<IAuditLogger>();
        var service = new RegistrationService(db, mockAuditLogger.Object);

        var result = await service.RegisterAsync(
            ValidRequest(password: "Password123", confirmPassword: "DifferentPass123"));

        Assert.False(result.Success);
        Assert.Equal("password_mismatch", result.Error);
        Assert.Null(result.UserId);
    }

    // -------------------------------------------------------------------------
    // 26.2.6 — Register_Success_AuditLogWritten
    // -------------------------------------------------------------------------
    [Fact]
    public async Task Register_Success_AuditLogWritten()
    {
        using var db = CreateInMemoryDb(nameof(Register_Success_AuditLogWritten));
        await SeedUserRoleAsync(db);

        var mockAuditLogger = new Mock<IAuditLogger>();
        var service = new RegistrationService(db, mockAuditLogger.Object);

        var result = await service.RegisterAsync(ValidRequest());

        Assert.True(result.Success);

        // Verify audit log was called once with event_type "user_registered"
        mockAuditLogger.Verify(
            a => a.LogAsync(
                It.Is<AuditEvent>(e =>
                    e.EventType == "user_registered" &&
                    e.UserId == result.UserId!.Value.ToString() &&
                    e.Details != null && e.Details.Contains("newuser")),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // -------------------------------------------------------------------------
    // 26.2.7 — Register_Success_UserHasDefaultUserRole
    // -------------------------------------------------------------------------
    [Fact]
    public async Task Register_Success_UserHasDefaultUserRole()
    {
        using var db = CreateInMemoryDb(nameof(Register_Success_UserHasDefaultUserRole));
        await SeedUserRoleAsync(db);

        var mockAuditLogger = new Mock<IAuditLogger>();
        var service = new RegistrationService(db, mockAuditLogger.Object);

        var result = await service.RegisterAsync(ValidRequest());

        Assert.True(result.Success);
        Assert.NotNull(result.UserId);

        // Verify the user has the "user" role assigned
        var userRole = await db.UserRoles
            .Include(ur => ur.Role)
            .FirstOrDefaultAsync(ur => ur.UserId == result.UserId!.Value);

        Assert.NotNull(userRole);
        Assert.Equal("user", userRole.Role.Name);
    }

    // -------------------------------------------------------------------------
    // Extra: no "user" role in DB — user is still created, role assignment skipped
    // -------------------------------------------------------------------------
    [Fact]
    public async Task Register_NoUserRoleInDb_UserCreatedWithoutRole()
    {
        using var db = CreateInMemoryDb(nameof(Register_NoUserRoleInDb_UserCreatedWithoutRole));
        // Intentionally NOT seeding the "user" role

        var mockAuditLogger = new Mock<IAuditLogger>();
        var service = new RegistrationService(db, mockAuditLogger.Object);

        var result = await service.RegisterAsync(ValidRequest());

        Assert.True(result.Success);
        Assert.NotNull(result.UserId);

        var userRoleCount = await db.UserRoles.CountAsync(ur => ur.UserId == result.UserId!.Value);
        Assert.Equal(0, userRoleCount);
    }
}
