using System.Security.Claims;
using OidcIdp.Domain.Models;

namespace OidcIdp.Domain.Interfaces;

public interface ITokenService
{
    Task<TokenSet> IssueTokenSetAsync(
        TokenIssuanceContext context, CancellationToken ct = default);

    Task<ClaimsPrincipal> ValidateAccessTokenAsync(
        string accessToken, CancellationToken ct = default);

    Task<TokenSet> RefreshTokensAsync(
        string refreshToken, string clientId, CancellationToken ct = default);

    Task RevokeTokenAsync(
        string token, string tokenTypeHint, string clientId, CancellationToken ct = default);

    Task<bool> IsTokenRevokedAsync(string jti, CancellationToken ct = default);
}
