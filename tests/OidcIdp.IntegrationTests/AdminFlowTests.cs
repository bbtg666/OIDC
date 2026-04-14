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

    // Well-known IDs from DatabaseSeeder
    private static readonly Guid AliceId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid BobId = Guid.Parse("00000000-0000-0000-0000-000000000002");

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

        // Seed alice (admin) and bob (user) with roles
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
        Assert.True(users.Count >= 2, "Should have at least alice and bob");

        var alice = users.FirstOrDefault(u => u.Username == "alice");
        var bob = users.FirstOrDefault(u => u.Username == "bob");

        Assert.NotNull(alice);
        Assert.NotNull(bob);

        Assert.Equal("alice@example.com", alice!.Email);
        Assert.Contains("admin", alice.Roles);
        Assert.True(alice.IsActive);

        Assert.Equal("bob@example.com", bob!.Email);
        Assert.Contains("user", bob.Roles);
        Assert.True(bob.IsActive);
    }

    /// <summary>
    /// Requirement 12.4: SetUserActiveAsync can deactivate a user and the change persists.
    /// </summary>
    [Fact]
    public async Task SetUserActive_Deactivate_PersistsChange()
    {
        // Bob starts active
        var beforeUsers = await _userService!.GetAllUsersAsync();
        var bobBefore = beforeUsers.First(u => u.UserId == BobId);
        Assert.True(bobBefore.IsActive);

        // Deactivate bob
        var result = await _userService.SetUserActiveAsync(BobId, isActive: false);
        Assert.True(result);

        // Verify persisted
        var afterUsers = await _userService.GetAllUsersAsync();
        var bobAfter = afterUsers.First(u => u.UserId == BobId);
        Assert.False(bobAfter.IsActive);
    }

    /// <summary>
    /// Requirement 12.4: SetUserActiveAsync can re-activate a user.
    /// </summary>
    [Fact]
    public async Task SetUserActive_Reactivate_PersistsChange()
    {
        // Deactivate first
        await _userService!.SetUserActiveAsync(BobId, isActive: false);

        // Re-activate
        var result = await _userService.SetUserActiveAsync(BobId, isActive: true);
        Assert.True(result);

        var users = await _userService.GetAllUsersAsync();
        var bob = users.First(u => u.UserId == BobId);
        Assert.True(bob.IsActive);
    }

    /// <summary>
    /// Requirement 12.4: AssignRoleAsync assigns "admin" role to bob and persists it.
    /// </summary>
    [Fact]
    public async Task AssignRole_Admin_ToBob_PersistsChange()
    {
        // Bob starts with only "user" role
        var beforeProfile = await _userService!.GetProfileAsync(BobId);
        Assert.NotNull(beforeProfile);
        Assert.DoesNotContain("admin", beforeProfile!.Roles);

        // Assign admin role
        var result = await _userService.AssignRoleAsync(BobId, "admin");
        Assert.True(result);

        // Verify persisted
        var afterProfile = await _userService.GetProfileAsync(BobId);
        Assert.NotNull(afterProfile);
        Assert.Contains("admin", afterProfile!.Roles);
        // Bob should still have "user" role too
        Assert.Contains("user", afterProfile.Roles);
    }

    /// <summary>
    /// Requirement 12.4: AssignRoleAsync is idempotent — assigning an existing role returns true.
    /// </summary>
    [Fact]
    public async Task AssignRole_Idempotent_DoesNotDuplicate()
    {
        // Alice already has "admin" role
        var result = await _userService!.AssignRoleAsync(AliceId, "admin");
        Assert.True(result);

        var profile = await _userService.GetProfileAsync(AliceId);
        Assert.NotNull(profile);
        // Should still have exactly one "admin" entry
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
        var result = await _userService!.AssignRoleAsync(BobId, "superadmin");
        Assert.False(result);
    }
}
