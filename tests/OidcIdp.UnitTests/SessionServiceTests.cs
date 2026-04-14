using Moq;
using OidcIdp.Infrastructure.Services;
using StackExchange.Redis;

namespace OidcIdp.UnitTests;

public class SessionServiceTests
{
    private static (IConnectionMultiplexer multiplexer, Dictionary<string, string> store, Dictionary<string, HashSet<string>> sets) CreateMockRedis()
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

        return (mockMultiplexer.Object, store, sets);
    }

    [Fact]
    public async Task CreateSession_ReturnsSessionWithCorrectTtl()
    {
        var (redis, _, _) = CreateMockRedis();
        var service = new SessionService(redis);

        var session = await service.CreateSessionAsync("user-1", "client-1", new[] { "openid" });

        Assert.NotNull(session.SessionId);
        Assert.Equal("user-1", session.UserId);
        var ttl = session.ExpiresAt - session.CreatedAt;
        Assert.True(Math.Abs(ttl.TotalHours - 8) < 0.01);
    }

    [Fact]
    public async Task GetActiveSession_ValidSession_ReturnsSession()
    {
        var (redis, _, _) = CreateMockRedis();
        var service = new SessionService(redis);

        var created = await service.CreateSessionAsync("user-1", "client-1", new[] { "openid" });
        var retrieved = await service.GetActiveSessionAsync(created.SessionId);

        Assert.NotNull(retrieved);
        Assert.Equal(created.SessionId, retrieved!.SessionId);
    }

    [Fact]
    public async Task GetActiveSession_NonExistentSession_ReturnsNull()
    {
        var (redis, _, _) = CreateMockRedis();
        var service = new SessionService(redis);

        var result = await service.GetActiveSessionAsync("non-existent-session-id");

        Assert.Null(result);
    }

    [Fact]
    public async Task InvalidateSession_DeletesSession()
    {
        var (redis, _, _) = CreateMockRedis();
        var service = new SessionService(redis);

        var session = await service.CreateSessionAsync("user-1", "client-1", new[] { "openid" });
        await service.InvalidateSessionAsync(session.SessionId);

        var retrieved = await service.GetActiveSessionAsync(session.SessionId);
        Assert.Null(retrieved);
    }

    [Fact]
    public async Task InvalidateAllUserSessions_DeletesAllSessions()
    {
        var (redis, _, _) = CreateMockRedis();
        var service = new SessionService(redis);

        var session1 = await service.CreateSessionAsync("user-1", "client-1", new[] { "openid" });
        var session2 = await service.CreateSessionAsync("user-1", "client-2", new[] { "openid", "profile" });

        await service.InvalidateAllUserSessionsAsync("user-1");

        var retrieved1 = await service.GetActiveSessionAsync(session1.SessionId);
        var retrieved2 = await service.GetActiveSessionAsync(session2.SessionId);

        Assert.Null(retrieved1);
        Assert.Null(retrieved2);
    }
}
