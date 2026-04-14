using Microsoft.EntityFrameworkCore;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Services;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace OidcIdp.IntegrationTests;

/// <summary>
/// Integration tests for admin user management flows:
/// list users, toggle active, assign role.
/// Validates Requirements 12.3, 12.4
/// </summary>
public class AdminFlowTests : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private RedisContainer? _redis;
    private OidcDbContext? _db;
    private StackExchange.Redis.IConnectionMultiplexer? _redisConn;

    private IUserService? _userService;

    // Well-known IDs from DatabaseSeeder (stable, not tied to any specific username)
    private static readonly Guid AdminUserId   = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid RegularUserId = Guid.Parse("00000000-0000-0000-0000-000000000002");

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

        // Seed admin and regular user with roles
        await DatabaseSeeder.SeedAsync(_db);

        _redisConn = StackExchange.Redis.ConnectionMultiplexer.Connect(_redis.GetConnectionString());
        _userService = new UserService(_db);
    }

    public async Task DisposeAsync()
    {
        if (_db != null) await _db.DisposeAsync();
        _redisConn?.Dispose();
        if (_postgres != null) await _postgres.DisposeAsync();
        if (_redis != null) await _redis.DisposeAsync();
    }

    /// <summary>
    /// Requirement 12.3: GetAllUsersAsync returns all users with correct data.
    /// </summary>
    [Fact]
    public async Task GetAllUsers_ReturnsAllSeededUsers()
    {
        var users = await _userService!.GetAllUsersAsync();

        Assert.NotNull(users);
        Assert.True(users.Count >= 2, "Should have at least 2 seeded users");

        // Use well-known IDs from DatabaseSeeder (stable across environments)
        var adminUser   = users.FirstOrDefault(u => u.UserId == AdminUserId);
        var regularUser = users.FirstOrDefault(u => u.UserId == RegularUserId);

        Assert.NotNull(adminUser);
        Assert.NotNull(regularUser);

        Assert.Contains("admin", adminUser!.Roles);
        Assert.True(adminUser.IsActive);

        Assert.Contains("user", regularUser!.Roles);
        Assert.True(regularUser.IsActive);
    }

    /// <summary>
    /// Requirement 12.4: SetUserActiveAsync can deactivate a user and the change persists.
    /// </summary>
    [Fact]
    public async Task SetUserActive_Deactivate_PersistsChange()
    {
        var beforeUsers = await _userService!.GetAllUsersAsync();
        var regularBefore = beforeUsers.First(u => u.UserId == RegularUserId);
        Assert.True(regularBefore.IsActive);

        var result = await _userService.SetUserActiveAsync(RegularUserId, isActive: false);
        Assert.True(result);

        var afterUsers = await _userService.GetAllUsersAsync();
        var regularAfter = afterUsers.First(u => u.UserId == RegularUserId);
        Assert.False(regularAfter.IsActive);
    }

    /// <summary>
    /// Requirement 12.4: SetUserActiveAsync can re-activate a user.
    /// </summary>
    [Fact]
    public async Task SetUserActive_Reactivate_PersistsChange()
    {
        await _userService!.SetUserActiveAsync(RegularUserId, isActive: false);

        var result = await _userService.SetUserActiveAsync(RegularUserId, isActive: true);
        Assert.True(result);

        var users = await _userService.GetAllUsersAsync();
        var regularUser = users.First(u => u.UserId == RegularUserId);
        Assert.True(regularUser.IsActive);
    }

    /// <summary>
    /// Requirement 12.4: AssignRoleAsync assigns "admin" role to regular user and persists it.
    /// </summary>
    [Fact]
    public async Task AssignRole_Admin_ToBob_PersistsChange()
    {
        var beforeProfile = await _userService!.GetProfileAsync(RegularUserId);
        Assert.NotNull(beforeProfile);
        Assert.DoesNotContain("admin", beforeProfile!.Roles);

        var result = await _userService.AssignRoleAsync(RegularUserId, "admin");
        Assert.True(result);

        var afterProfile = await _userService.GetProfileAsync(RegularUserId);
        Assert.NotNull(afterProfile);
        Assert.Contains("admin", afterProfile!.Roles);
        Assert.Contains("user", afterProfile.Roles);
    }

    /// <summary>
    /// Requirement 12.4: AssignRoleAsync is idempotent — assigning an existing role returns true.
    /// </summary>
    [Fact]
    public async Task AssignRole_Idempotent_DoesNotDuplicate()
    {
        // Admin user already has "admin" role
        var result = await _userService!.AssignRoleAsync(AdminUserId, "admin");
        Assert.True(result);

        var profile = await _userService.GetProfileAsync(AdminUserId);
        Assert.NotNull(profile);
        var adminCount = profile!.Roles.Count(r => r == "admin");
        Assert.Equal(1, adminCount);
    }

    /// <summary>
    /// Requirement 12.4: SetUserActiveAsync returns false for non-existent user.
    /// </summary>
    [Fact]
    public async Task SetUserActive_NonExistentUser_ReturnsFalse()
    {
        var result = await _userService!.SetUserActiveAsync(Guid.NewGuid(), isActive: false);
        Assert.False(result);
    }

    /// <summary>
    /// Requirement 12.4: AssignRoleAsync returns false for non-existent role.
    /// </summary>
    [Fact]
    public async Task AssignRole_NonExistentRole_ReturnsFalse()
    {
        var result = await _userService!.AssignRoleAsync(RegularUserId, "superadmin");
        Assert.False(result);
    }
}
