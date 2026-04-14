using System.Text.Json;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using StackExchange.Redis;

namespace OidcIdp.Infrastructure.Services;

public class SessionService : ISessionService
{
    private readonly IDatabase _redis;
    private const int SessionTtlHours = 8;

    public SessionService(IConnectionMultiplexer redis)
    {
        _redis = redis.GetDatabase();
    }

    public async Task<Session> CreateSessionAsync(
        string userId, string clientId, IEnumerable<string> scopes,
        CancellationToken ct = default)
    {
        var sessionId = Guid.NewGuid().ToString();
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddHours(SessionTtlHours);

        var session = new Session(
            SessionId: sessionId,
            UserId: userId,
            ClientId: clientId,
            Scopes: scopes.ToArray(),
            CreatedAt: now,
            ExpiresAt: expiresAt
        );

        var sessionKey = $"session:{sessionId}";
        var sessionJson = JsonSerializer.Serialize(session);
        await _redis.StringSetAsync(sessionKey, sessionJson, TimeSpan.FromHours(SessionTtlHours));

        // Track session under user
        var userSessionsKey = $"user_sessions:{userId}";
        await _redis.SetAddAsync(userSessionsKey, sessionId);
        await _redis.KeyExpireAsync(userSessionsKey, TimeSpan.FromHours(SessionTtlHours + 1));

        return session;
    }

    public async Task<Session?> GetActiveSessionAsync(
        string sessionId, CancellationToken ct = default)
    {
        var sessionKey = $"session:{sessionId}";
        var sessionJson = await _redis.StringGetAsync(sessionKey);

        if (!sessionJson.HasValue)
            return null;

        return JsonSerializer.Deserialize<Session>(sessionJson!);
    }

    public async Task InvalidateSessionAsync(string sessionId, CancellationToken ct = default)
    {
        var sessionKey = $"session:{sessionId}";

        // Get session to find userId for cleanup
        var sessionJson = await _redis.StringGetAsync(sessionKey);
        if (sessionJson.HasValue)
        {
            var session = JsonSerializer.Deserialize<Session>(sessionJson!);
            if (session != null)
            {
                var userSessionsKey = $"user_sessions:{session.UserId}";
                await _redis.SetRemoveAsync(userSessionsKey, sessionId);
            }
        }

        await _redis.KeyDeleteAsync(sessionKey);
    }

    public async Task InvalidateAllUserSessionsAsync(
        string userId, CancellationToken ct = default)
    {
        var userSessionsKey = $"user_sessions:{userId}";
        var sessionIds = await _redis.SetMembersAsync(userSessionsKey);

        var deleteTasks = sessionIds
            .Select(id => _redis.KeyDeleteAsync($"session:{id}"))
            .ToList();

        await Task.WhenAll(deleteTasks);
        await _redis.KeyDeleteAsync(userSessionsKey);
    }
}
