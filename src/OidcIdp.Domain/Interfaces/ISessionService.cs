using OidcIdp.Domain.Models;

namespace OidcIdp.Domain.Interfaces;

public interface ISessionService
{
    Task<Session> CreateSessionAsync(
        string userId, string clientId, IEnumerable<string> scopes,
        CancellationToken ct = default);

    Task<Session?> GetActiveSessionAsync(
        string sessionId, CancellationToken ct = default);

    Task InvalidateSessionAsync(string sessionId, CancellationToken ct = default);

    Task InvalidateAllUserSessionsAsync(
        string userId, CancellationToken ct = default);
}
