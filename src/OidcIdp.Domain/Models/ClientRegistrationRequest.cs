namespace OidcIdp.Domain.Models;

public record ClientRegistrationRequest(
    string ClientName,
    string[] RedirectUris,
    string ClientType = "confidential",
    string[]? AllowedScopes = null,
    string[]? GrantTypes = null
);
