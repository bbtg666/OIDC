using OidcIdp.Domain.Models;

namespace OidcIdp.Domain.Interfaces;

public interface IAuthorizationService
{
    Task<AuthorizationRequestResult> ValidateAuthorizationRequestAsync(
        AuthorizationRequest request, CancellationToken ct = default);

    Task<string> IssueAuthorizationCodeAsync(
        string userId, AuthorizationRequest request, CancellationToken ct = default);

    Task<TokenResponse> ExchangeCodeForTokensAsync(
        TokenRequest request, CancellationToken ct = default);
}
