using OidcIdp.Domain.Models;

namespace OidcIdp.Domain.Interfaces;

public interface IConsentService
{
    Task<ConsentCheckResult> CheckConsentAsync(
        string userId, string clientId, IEnumerable<string> requestedScopes,
        CancellationToken ct = default);

    Task SaveConsentAsync(
        string userId, string clientId, IEnumerable<string> grantedScopes,
        CancellationToken ct = default);
}
