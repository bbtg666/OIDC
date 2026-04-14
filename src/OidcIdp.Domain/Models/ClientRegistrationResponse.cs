namespace OidcIdp.Domain.Models;

public record ClientRegistrationResponse(
    string ClientId,
    string? ClientSecret,
    string ClientName,
    string ClientType,
    string[] RedirectUris
);
