using Moq;
using OidcIdp.Infrastructure.Services;
using StackExchange.Redis;

namespace OidcIdp.UnitTests;

/// <summary>
/// Unit tests for logout flow (Task 17.3)
/// Tests: single session logout, multiple sessions logout, already expired session
/// </summary>
public class LogoutTests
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
    public async Task SingleSessionLogout_InvalidatesSession()
    {
        var (redis, _, _) = CreateMockRedis();
        var service = new SessionService(redis);

        var session = await service.CreateSessionAsync("user-1", "client-1", new[] { "openid" });

        // Verify session exists
        var before = await service.GetActiveSessionAsync(session.SessionId);
        Assert.NotNull(before);

        // Logout
        await service.InvalidateAllUserSessionsAsync("user-1");

        // Session must be gone
        var after = await service.GetActiveSessionAsync(session.SessionId);
        Assert.Null(after);
    }

    [Fact]
    public async Task MultipleSessionsLogout_InvalidatesAllSessions()
    {
        var (redis, _, _) = CreateMockRedis();
        var service = new SessionService(redis);

        // Create 3 sessions for the same user
        var session1 = await service.CreateSessionAsync("user-2", "client-a", new[] { "openid" });
        var session2 = await service.CreateSessionAsync("user-2", "client-b", new[] { "openid", "profile" });
        var session3 = await service.CreateSessionAsync("user-2", "client-c", new[] { "openid", "email" });

        // Verify all sessions exist
        Assert.NotNull(await service.GetActiveSessionAsync(session1.SessionId));
        Assert.NotNull(await service.GetActiveSessionAsync(session2.SessionId));
        Assert.NotNull(await service.GetActiveSessionAsync(session3.SessionId));

        // Global logout
        await service.InvalidateAllUserSessionsAsync("user-2");

        // All sessions must be gone
        Assert.Null(await service.GetActiveSessionAsync(session1.SessionId));
        Assert.Null(await service.GetActiveSessionAsync(session2.SessionId));
        Assert.Null(await service.GetActiveSessionAsync(session3.SessionId));
    }

    [Fact]
    public async Task LogoutWithAlreadyExpiredSession_DoesNotThrow()
    {
        var (redis, _, _) = CreateMockRedis();
        var service = new SessionService(redis);

        // Invalidate a session that was never created (simulates already-expired session)
        var nonExistentSessionId = Guid.NewGuid().ToString();

        // Should not throw
        var exception = await Record.ExceptionAsync(
            () => service.InvalidateSessionAsync(nonExistentSessionId));

        Assert.Null(exception);
    }

    [Fact]
    public async Task GlobalLogoutForUserWithNoSessions_DoesNotThrow()
    {
        var (redis, _, _) = CreateMockRedis();
        var service = new SessionService(redis);

        // User with no sessions — should not throw
        var exception = await Record.ExceptionAsync(
            () => service.InvalidateAllUserSessionsAsync("user-with-no-sessions"));

        Assert.Null(exception);
    }

    [Fact]
    public async Task LogoutDoesNotAffectOtherUsersSession()
    {
        var (redis, _, _) = CreateMockRedis();
        var service = new SessionService(redis);

        var sessionUser1 = await service.CreateSessionAsync("user-A", "client-1", new[] { "openid" });
        var sessionUser2 = await service.CreateSessionAsync("user-B", "client-1", new[] { "openid" });

        // Logout user-A only
        await service.InvalidateAllUserSessionsAsync("user-A");

        // user-A's session is gone
        Assert.Null(await service.GetActiveSessionAsync(sessionUser1.SessionId));

        // user-B's session is still active
        Assert.NotNull(await service.GetActiveSessionAsync(sessionUser2.SessionId));
    }
}
