using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using Microsoft.EntityFrameworkCore;
using Moq;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Services;
using StackExchange.Redis;

namespace OidcIdp.UnitTests.Properties;

// Feature: oidc-identity-provider
public class CredentialPropertyTests
{
    private static OidcDbContext CreateInMemoryDb(string dbName)
    {
        var options = new DbContextOptionsBuilder<OidcDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new OidcDbContext(options);
    }

    private static IConnectionMultiplexer CreateMockRedis()
    {
        var store = new Dictionary<string, string>();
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

    // Property 5: Account Lockout After Failed Attempts
    // Feature: oidc-identity-provider, Property 5: Account Lockout After Failed Attempts
    // Validates: Requirements 2.2
    [Property(MaxTest = 20)]
    public Property AccountLockout_AfterFiveFailedAttempts()
    {
        return Prop.ForAll(
            Arb.From(Gen.Choose(5, 10)),
            failedAttempts =>
            {
                var dbName = $"Lockout_{Guid.NewGuid()}";
                using var db = CreateInMemoryDb(dbName);
                var redis = CreateMockRedis();
                var validator = new CredentialValidator(db, redis);

                // Record N failed attempts
                for (int i = 0; i < failedAttempts; i++)
                {
                    validator.RecordFailedAttemptAsync("testuser").GetAwaiter().GetResult();
                }

                var lockStatus = validator.GetLockStatusAsync("testuser").GetAwaiter().GetResult();
                return lockStatus.IsLocked;
            });
    }
}
