using Microsoft.EntityFrameworkCore;
using Moq;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Data.Entities;
using OidcIdp.Infrastructure.Services;
using OidcIdp.UnitTests.Helpers;
using StackExchange.Redis;

namespace OidcIdp.UnitTests;

public class CredentialValidatorTests
{
    private static OidcDbContext CreateInMemoryDb(string dbName)
    {
        var options = new DbContextOptionsBuilder<OidcDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new OidcDbContext(options);
    }

    private static IConnectionMultiplexer CreateMockRedis(Dictionary<string, string>? initialData = null)
    {
        var store = new Dictionary<string, string>();
        if (initialData != null)
            foreach (var kv in initialData)
                store[kv.Key] = kv.Value;

        var mockDb = new Mock<IDatabase>();
        var mockMultiplexer = new Mock<IConnectionMultiplexer>();

        mockDb.Setup(d => d.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisKey key, CommandFlags _) =>
            {
                var k = (string)key!;
                return store.TryGetValue(k, out var v) ? (RedisValue)v : RedisValue.Null;
            });

        // Expiration overload — TimeSpan implicitly converts to Expiration in StackExchange.Redis 2.x
        mockDb.Setup(d => d.StringSetAsync(
                It.IsAny<RedisKey>(),
                It.IsAny<RedisValue>(),
                It.IsAny<Expiration>(),
                It.IsAny<ValueCondition>(),
                It.IsAny<CommandFlags>()))
            .Callback<RedisKey, RedisValue, Expiration, ValueCondition, CommandFlags>(
                (key, value, expiry, cond, flags) =>
                    store[(string)key!] = value.ToString())
            .ReturnsAsync(true);

        // 6-param overload
        mockDb.Setup(d => d.StringSetAsync(
                It.IsAny<RedisKey>(),
                It.IsAny<RedisValue>(),
                It.IsAny<TimeSpan?>(),
                It.IsAny<bool>(),
                It.IsAny<When>(),
                It.IsAny<CommandFlags>()))
            .Callback<RedisKey, RedisValue, TimeSpan?, bool, When, CommandFlags>(
                (key, value, expiry, keepTtl, when, flags) =>
                    store[(string)key!] = value.ToString())
            .ReturnsAsync(true);

        // 5-param overload
        mockDb.Setup(d => d.StringSetAsync(
                It.IsAny<RedisKey>(),
                It.IsAny<RedisValue>(),
                It.IsAny<TimeSpan?>(),
                It.IsAny<When>(),
                It.IsAny<CommandFlags>()))
            .Callback<RedisKey, RedisValue, TimeSpan?, When, CommandFlags>(
                (key, value, expiry, when, flags) =>
                    store[(string)key!] = value.ToString())
            .ReturnsAsync(true);

        // 4-param overload
        mockDb.Setup(d => d.StringSetAsync(
                It.IsAny<RedisKey>(),
                It.IsAny<RedisValue>(),
                It.IsAny<TimeSpan?>(),
                It.IsAny<When>()))
            .Callback<RedisKey, RedisValue, TimeSpan?, When>(
                (key, value, expiry, when) =>
                    store[(string)key!] = value.ToString())
            .ReturnsAsync(true);

        mockDb.Setup(d => d.KeyTimeToLiveAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisKey key, CommandFlags _) => (TimeSpan?)TimeSpan.FromMinutes(15));

        mockDb.Setup(d => d.KeyDeleteAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisKey key, CommandFlags _) => store.Remove((string)key!));

        mockMultiplexer.Setup(m => m.GetDatabase(It.IsAny<int>(), It.IsAny<object>()))
            .Returns(mockDb.Object);

        return mockMultiplexer.Object;
    }

    private static UserEntity CreateUser(string username, string password)
    {
        return new UserEntity
        {
            Id = Guid.NewGuid(),
            Username = username,
            Email = $"{username}@example.com",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    [Fact]
    public async Task Validate_CorrectCredentials_ReturnsSuccess()
    {
        var dbName = nameof(Validate_CorrectCredentials_ReturnsSuccess);
        using var db = CreateInMemoryDb(dbName);
        db.Users.Add(CreateUser(UnitTestData.AdminUsername, UnitTestData.ValidPassword));
        await db.SaveChangesAsync();

        var validator = new CredentialValidator(db, CreateMockRedis());
        var result = await validator.ValidateAsync(UnitTestData.AdminUsername, UnitTestData.ValidPassword);

        Assert.True(result.IsValid);
        Assert.NotNull(result.UserId);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task Validate_WrongPassword_ReturnsFailure()
    {
        var dbName = nameof(Validate_WrongPassword_ReturnsFailure);
        using var db = CreateInMemoryDb(dbName);
        db.Users.Add(CreateUser(UnitTestData.AdminUsername, UnitTestData.ValidPassword));
        await db.SaveChangesAsync();

        var validator = new CredentialValidator(db, CreateMockRedis());
        var result = await validator.ValidateAsync(UnitTestData.AdminUsername, UnitTestData.InvalidPassword);

        Assert.False(result.IsValid);
        Assert.Equal("invalid_credentials", result.Error);
    }

    [Fact]
    public async Task Validate_LockedAccount_ReturnsAccountLocked()
    {
        var dbName = nameof(Validate_LockedAccount_ReturnsAccountLocked);
        using var db = CreateInMemoryDb(dbName);
        db.Users.Add(CreateUser(UnitTestData.AdminUsername, UnitTestData.ValidPassword));
        await db.SaveChangesAsync();

        // Pre-populate Redis with lockout state (5 failed attempts)
        var redis = CreateMockRedis(new Dictionary<string, string>
            { [$"lockout:{UnitTestData.AdminUsername}"] = "5" });
        var validator = new CredentialValidator(db, redis);

        var result = await validator.ValidateAsync(UnitTestData.AdminUsername, UnitTestData.ValidPassword);

        Assert.False(result.IsValid);
        Assert.Equal("account_locked", result.Error);
    }

    [Fact]
    public async Task GetLockStatus_AfterFiveFailures_IsLocked()
    {
        var dbName = nameof(GetLockStatus_AfterFiveFailures_IsLocked);
        using var db = CreateInMemoryDb(dbName);
        var validator = new CredentialValidator(db, CreateMockRedis());

        for (int i = 0; i < 5; i++)
            await validator.RecordFailedAttemptAsync(UnitTestData.AdminUsername);

        var lockStatus = await validator.GetLockStatusAsync(UnitTestData.AdminUsername);
        Assert.True(lockStatus.IsLocked);
    }

    [Fact]
    public async Task GetLockStatus_UnlockedAfterTtlExpiry_IsNotLocked()
    {
        var dbName = nameof(GetLockStatus_UnlockedAfterTtlExpiry_IsNotLocked);
        using var db = CreateInMemoryDb(dbName);
        // Redis with no lockout key (simulates TTL expiry)
        var validator = new CredentialValidator(db, CreateMockRedis());

        var lockStatus = await validator.GetLockStatusAsync(UnitTestData.AdminUsername);
        Assert.False(lockStatus.IsLocked);
    }
}
