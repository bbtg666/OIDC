namespace OidcIdp.Domain.Models;

public record TokenIssuanceContext(
    string UserId,
    string ClientId,
    string[] Scopes,
    string? Nonce = null,
    string? RefreshTokenId = null
);
