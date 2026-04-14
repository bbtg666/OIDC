using Microsoft.EntityFrameworkCore;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Data.Entities;
using OidcIdp.Infrastructure.Services;
using OidcIdp.UnitTests.Helpers;

namespace OidcIdp.UnitTests;

/// <summary>
/// Unit tests for UserService.
/// Requirements: 11.2, 11.3, 12.3, 12.4
/// </summary>
public class UserServiceTests
{
    private static OidcDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<OidcDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new OidcDbContext(options);
    }

    private static async Task<(UserEntity user, RoleEntity adminRole, RoleEntity userRole)> SeedUserWithRolesAsync(
        OidcDbContext db, bool addAdminRole = true)
    {
        var adminRole = new RoleEntity { Id = Guid.NewGuid(), Name = "admin" };
        var userRole = new RoleEntity { Id = Guid.NewGuid(), Name = "user" };
        db.Roles.AddRange(adminRole, userRole);

        var user = new UserEntity
        {
            Id = Guid.NewGuid(),
            Username = UnitTestData.AdminUsername,
            Email = UnitTestData.AdminEmail,
            EmailVerified = true,
            GivenName = UnitTestData.AdminGivenName,
            FamilyName = UnitTestData.AdminFamilyName,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(UnitTestData.ValidPassword),
            IsActive = true
        };
        db.Users.Add(user);

        if (addAdminRole)
        {
            db.UserRoles.Add(new UserRoleEntity
            {
                UserId = user.Id,
                RoleId = adminRole.Id
            });
        }

        await db.SaveChangesAsync();
        return (user, adminRole, userRole);
    }

    // -------------------------------------------------------------------------
    // GetProfileAsync
    // -------------------------------------------------------------------------

    [Fact]
    public async Task GetProfile_ExistingUser_ReturnsProfile()
    {
        using var db = CreateContext();
        var (user, adminRole, _) = await SeedUserWithRolesAsync(db);
        var service = new UserService(db);

        var result = await service.GetProfileAsync(user.Id);

        Assert.NotNull(result);
        Assert.Equal(user.Id, result.UserId);
        Assert.Equal(UnitTestData.AdminUsername, result.Username);
        Assert.Equal(UnitTestData.AdminEmail, result.Email);
        Assert.True(result.EmailVerified);
        Assert.Equal(UnitTestData.AdminGivenName, result.GivenName);
        Assert.Equal(UnitTestData.AdminFamilyName, result.FamilyName);
        Assert.Contains("admin", result.Roles);
    }

    [Fact]
    public async Task GetProfile_NonExistentUser_ReturnsNull()
    {
        using var db = CreateContext();
        var service = new UserService(db);

        var result = await service.GetProfileAsync(Guid.NewGuid());

        Assert.Null(result);
    }

    // -------------------------------------------------------------------------
    // UpdateProfileAsync
    // -------------------------------------------------------------------------

    [Fact]
    public async Task UpdateProfile_ValidRequest_UpdatesFields()
    {
        using var db = CreateContext();
        var (user, _, _) = await SeedUserWithRolesAsync(db);
        var service = new UserService(db);

        var request = new UpdateProfileRequest(
            GivenName: "Updated-Given",
            FamilyName: "Updated-Family",
            PictureUrl: "https://example.com/pic.jpg"
        );

        var success = await service.UpdateProfileAsync(user.Id, request);

        Assert.True(success);

        var updated = await db.Users.FindAsync(user.Id);
        Assert.NotNull(updated);
        Assert.Equal("Updated-Given", updated.GivenName);
        Assert.Equal("Updated-Family", updated.FamilyName);
        Assert.Equal("https://example.com/pic.jpg", updated.PictureUrl);
    }

    [Fact]
    public async Task UpdateProfile_NonExistentUser_ReturnsFalse()
    {
        using var db = CreateContext();
        var service = new UserService(db);

        var result = await service.UpdateProfileAsync(
            Guid.NewGuid(),
            new UpdateProfileRequest("Name", "Last", null));

        Assert.False(result);
    }

    // -------------------------------------------------------------------------
    // GetAllUsersAsync
    // -------------------------------------------------------------------------

    [Fact]
    public async Task GetAllUsers_ReturnsAllUsersWithRoles()
    {
        using var db = CreateContext();
        var (user, adminRole, userRole) = await SeedUserWithRolesAsync(db);

        // Add a second user with "user" role
        var secondUser = new UserEntity
        {
            Id = Guid.NewGuid(),
            Username = UnitTestData.RegularUsername,
            Email = UnitTestData.RegularEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(UnitTestData.ValidPassword),
            IsActive = true
        };
        db.Users.Add(secondUser);
        db.UserRoles.Add(new UserRoleEntity { UserId = secondUser.Id, RoleId = userRole.Id });
        await db.SaveChangesAsync();

        var service = new UserService(db);
        var result = await service.GetAllUsersAsync();

        Assert.Equal(2, result.Count);

        var adminItem = result.First(u => u.Username == UnitTestData.AdminUsername);
        Assert.Contains("admin", adminItem.Roles);

        var regularItem = result.First(u => u.Username == UnitTestData.RegularUsername);
        Assert.Contains("user", regularItem.Roles);
    }

    // -------------------------------------------------------------------------
    // SetUserActiveAsync
    // -------------------------------------------------------------------------

    [Fact]
    public async Task SetUserActive_TogglesActiveStatus()
    {
        using var db = CreateContext();
        var (user, _, _) = await SeedUserWithRolesAsync(db);
        var service = new UserService(db);

        // Deactivate
        var result = await service.SetUserActiveAsync(user.Id, false);
        Assert.True(result);

        var deactivated = await db.Users.FindAsync(user.Id);
        Assert.False(deactivated!.IsActive);

        // Reactivate
        await service.SetUserActiveAsync(user.Id, true);
        var reactivated = await db.Users.FindAsync(user.Id);
        Assert.True(reactivated!.IsActive);
    }

    // -------------------------------------------------------------------------
    // AssignRoleAsync
    // -------------------------------------------------------------------------

    [Fact]
    public async Task AssignRole_NewRole_AddsUserRole()
    {
        using var db = CreateContext();
        // Seed user WITHOUT admin role initially
        var (user, _, userRole) = await SeedUserWithRolesAsync(db, addAdminRole: false);
        var service = new UserService(db);

        var result = await service.AssignRoleAsync(user.Id, "user");

        Assert.True(result);
        var hasRole = await db.UserRoles.AnyAsync(ur => ur.UserId == user.Id && ur.RoleId == userRole.Id);
        Assert.True(hasRole);
    }

    [Fact]
    public async Task AssignRole_AlreadyHasRole_ReturnsTrueIdempotent()
    {
        using var db = CreateContext();
        var (user, _, _) = await SeedUserWithRolesAsync(db); // already has "admin"
        var service = new UserService(db);

        // Assign "admin" again — should be idempotent
        var result = await service.AssignRoleAsync(user.Id, "admin");

        Assert.True(result);
        var count = await db.UserRoles.CountAsync(ur => ur.UserId == user.Id);
        Assert.Equal(1, count); // still only one entry
    }

    // -------------------------------------------------------------------------
    // RemoveRoleAsync
    // -------------------------------------------------------------------------

    [Fact]
    public async Task RemoveRole_ExistingRole_RemovesUserRole()
    {
        using var db = CreateContext();
        var (user, _, _) = await SeedUserWithRolesAsync(db); // has "admin"
        var service = new UserService(db);

        var result = await service.RemoveRoleAsync(user.Id, "admin");

        Assert.True(result);
        var hasRole = await db.UserRoles.AnyAsync(ur => ur.UserId == user.Id);
        Assert.False(hasRole);
    }

    [Fact]
    public async Task RemoveRole_NonExistentRole_ReturnsFalse()
    {
        using var db = CreateContext();
        var (user, _, _) = await SeedUserWithRolesAsync(db);
        var service = new UserService(db);

        // "user" role exists in DB but user doesn't have it
        var result = await service.RemoveRoleAsync(user.Id, "user");

        Assert.False(result);
    }

    // -------------------------------------------------------------------------
    // AdminResetPasswordAsync
    // -------------------------------------------------------------------------

    [Fact]
    public async Task AdminResetPassword_ValidUser_UpdatesPasswordHash()
    {
        using var db = CreateContext();
        var (user, _, _) = await SeedUserWithRolesAsync(db);
        var originalHash = user.PasswordHash;
        var service = new UserService(db);

        var result = await service.AdminResetPasswordAsync(user.Id, "newSecurePass!");

        Assert.True(result);

        var updated = await db.Users.FindAsync(user.Id);
        Assert.NotNull(updated);
        Assert.NotEqual(originalHash, updated.PasswordHash);
        Assert.True(BCrypt.Net.BCrypt.Verify("newSecurePass!", updated.PasswordHash));
    }

    // -------------------------------------------------------------------------
    // HasRoleAsync
    // -------------------------------------------------------------------------

    [Fact]
    public async Task HasRole_UserHasRole_ReturnsTrue()
    {
        using var db = CreateContext();
        var (user, _, _) = await SeedUserWithRolesAsync(db); // has "admin"
        var service = new UserService(db);

        var result = await service.HasRoleAsync(user.Id, "admin");

        Assert.True(result);
    }

    [Fact]
    public async Task HasRole_UserDoesNotHaveRole_ReturnsFalse()
    {
        using var db = CreateContext();
        var (user, _, _) = await SeedUserWithRolesAsync(db); // has "admin", not "user"
        var service = new UserService(db);

        var result = await service.HasRoleAsync(user.Id, "user");

        Assert.False(result);
    }
}
