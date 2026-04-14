using FsCheck;
using FsCheck.Xunit;
using Moq;
using OidcIdp.Infrastructure.Services;
using StackExchange.Redis;

namespace OidcIdp.UnitTests.Properties;

// Feature: oidc-identity-provider
public class SessionPropertyTests
{
    private static (IConnectionMultiplexer multiplexer, Dictionary<string, string> store) CreateMockRedis()
    {
        var store = new Dictionary<string, string>();
        var sets = new Dictionary<string, HashSet<string>>();
        var mockDb = new Mock<IDatabase>();
        var mockMultiplexer = new Mock<IConnectionMultiplexer>();

        mockDb.Setup(d => d.StringSetAsync(
                It.IsAny<RedisKey>(),
                It.IsAny<RedisValue>(),
                It.IsAny<Expiration>(),
                It.IsAny<ValueCondition>(),
                It.IsAny<CommandFlags>()))
            .Callback<RedisKey, RedisValue, Expiration, ValueCondition, CommandFlags>(
                (key, value, expiry, cond, flags) => store[(string)key!] = value.ToString())
            .ReturnsAsync(true);

        mockDb.Setup(d => d.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisKey key, CommandFlags _) =>
            {
                var k = (string)key!;
                return store.TryGetValue(k, out var v) ? (RedisValue)v : RedisValue.Null;
            });

        mockDb.Setup(d => d.KeyDeleteAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisKey key, CommandFlags _) =>
            {
                var k = (string)key!;
                store.Remove(k);
                sets.Remove(k);
                return true;
            });

        mockDb.Setup(d => d.SetAddAsync(It.IsAny<RedisKey>(), It.IsAny<RedisValue>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisKey key, RedisValue value, CommandFlags _) =>
            {
                var k = (string)key!;
                if (!sets.ContainsKey(k)) sets[k] = new HashSet<string>();
                return sets[k].Add(value.ToString());
            });

        mockDb.Setup(d => d.SetMembersAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisKey key, CommandFlags _) =>
            {
                var k = (string)key!;
                if (!sets.ContainsKey(k)) return Array.Empty<RedisValue>();
                return sets[k].Select(s => (RedisValue)s).ToArray();
            });

        mockDb.Setup(d => d.SetRemoveAsync(It.IsAny<RedisKey>(), It.IsAny<RedisValue>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisKey key, RedisValue value, CommandFlags _) =>
            {
                var k = (string)key!;
                return sets.ContainsKey(k) && sets[k].Remove(value.ToString());
            });

        mockDb.Setup(d => d.KeyExpireAsync(
                It.IsAny<RedisKey>(),
                It.IsAny<TimeSpan?>(),
                It.IsAny<ExpireWhen>(),
                It.IsAny<CommandFlags>()))
            .ReturnsAsync(true);

        mockMultiplexer.Setup(m => m.GetDatabase(It.IsAny<int>(), It.IsAny<object>()))
            .Returns(mockDb.Object);

        return (mockMultiplexer.Object, store);
    }

    // Property 6: Session TTL
    // Feature: oidc-identity-provider, Property 6: Session TTL
    // Validates: Requirements 2.3
    [Property(MaxTest = 100)]
    public bool Session_CreatedWithCorrect8HourTtl(NonEmptyString userId, NonEmptyString clientId)
    {
        var (redis, _) = CreateMockRedis();
        var service = new SessionService(redis);

        var session = service.CreateSessionAsync(userId.Get, clientId.Get, new[] { "openid" })
            .GetAwaiter().GetResult();

        var expectedTtl = TimeSpan.FromHours(8);
        var actualTtl = session.ExpiresAt - session.CreatedAt;

        return Math.Abs((actualTtl - expectedTtl).TotalSeconds) < 1;
    }

    // Property 7: SSO Valid Session
    // Feature: oidc-identity-provider, Property 7: SSO Valid Session
    // Validates: Requirements 2.4
    [Property(MaxTest = 100)]
    public bool ValidSession_IsRetrievable_ForAnyClient(NonEmptyString userId, NonEmptyString clientId)
    {
        var (redis, _) = CreateMockRedis();
        var service = new SessionService(redis);

        var session = service.CreateSessionAsync(userId.Get, clientId.Get, new[] { "openid" })
            .GetAwaiter().GetResult();

        var retrieved = service.GetActiveSessionAsync(session.SessionId)
            .GetAwaiter().GetResult();

        return retrieved != null && retrieved.SessionId == session.SessionId;
    }
}
