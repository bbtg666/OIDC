namespace OidcIdp.Domain.Models;

public record OidcClient(
    string ClientId,
    string ClientName,
    string ClientType,
    string[] RedirectUris,
    string[] AllowedScopes,
    string[] GrantTypes,
    bool RequireConsent = true
);
