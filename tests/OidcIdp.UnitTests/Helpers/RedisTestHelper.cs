using Moq;
using StackExchange.Redis;

namespace OidcIdp.UnitTests.Helpers;

/// <summary>
/// Creates a Moq-based in-memory Redis mock.
/// Note: StringSetAsync(key, value, TimeSpan) resolves to the
/// (RedisKey, RedisValue, Expiration, ValueCondition, CommandFlags) overload in StackExchange.Redis 2.x.
/// </summary>
public static class RedisTestHelper
{
    public static IConnectionMultiplexer CreateFakeMultiplexer()
    {
        var store = new Dictionary<string, string>();
        var mockDb = new Mock<IDatabase>(MockBehavior.Loose);
        var mockMultiplexer = new Mock<IConnectionMultiplexer>(MockBehavior.Loose);

        // StringGetAsync
        mockDb.Setup(d => d.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisKey key, CommandFlags _) =>
            {
                var k = (string)key!;
                return store.TryGetValue(k, out var v) ? (RedisValue)v : RedisValue.Null;
            });

        // StringSetAsync - the actual overload called when passing TimeSpan:
        // StringSetAsync(RedisKey, RedisValue, Expiration, ValueCondition, CommandFlags)
        mockDb.Setup(d => d.StringSetAsync(
                It.IsAny<RedisKey>(),
                It.IsAny<RedisValue>(),
                It.IsAny<Expiration>(),
                It.IsAny<ValueCondition>(),
                It.IsAny<CommandFlags>()))
            .Callback<RedisKey, RedisValue, Expiration, ValueCondition, CommandFlags>(
                (key, value, _, _, _) => store[(string)key!] = value.ToString())
            .ReturnsAsync(true);

        // Also mock the TimeSpan? overloads as fallback
        mockDb.Setup(d => d.StringSetAsync(
                It.IsAny<RedisKey>(),
                It.IsAny<RedisValue>(),
                It.IsAny<TimeSpan?>(),
                It.IsAny<When>()))
            .Callback<RedisKey, RedisValue, TimeSpan?, When>(
                (key, value, _, _) => store[(string)key!] = value.ToString())
            .ReturnsAsync(true);

        mockDb.Setup(d => d.StringSetAsync(
                It.IsAny<RedisKey>(),
                It.IsAny<RedisValue>(),
                It.IsAny<TimeSpan?>(),
                It.IsAny<When>(),
                It.IsAny<CommandFlags>()))
            .Callback<RedisKey, RedisValue, TimeSpan?, When, CommandFlags>(
                (key, value, _, _, _) => store[(string)key!] = value.ToString())
            .ReturnsAsync(true);

        mockDb.Setup(d => d.StringSetAsync(
                It.IsAny<RedisKey>(),
                It.IsAny<RedisValue>(),
                It.IsAny<TimeSpan?>(),
                It.IsAny<bool>(),
                It.IsAny<When>(),
                It.IsAny<CommandFlags>()))
            .Callback<RedisKey, RedisValue, TimeSpan?, bool, When, CommandFlags>(
                (key, value, _, _, _, _) => store[(string)key!] = value.ToString())
            .ReturnsAsync(true);

        // KeyExistsAsync
        mockDb.Setup(d => d.KeyExistsAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisKey key, CommandFlags _) => store.ContainsKey((string)key!));

        // KeyDeleteAsync (single key)
        mockDb.Setup(d => d.KeyDeleteAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisKey key, CommandFlags _) => store.Remove((string)key!));

        mockMultiplexer.Setup(m => m.GetDatabase(It.IsAny<int>(), It.IsAny<object>()))
            .Returns(mockDb.Object);

        return mockMultiplexer.Object;
    }
}
