namespace OidcIdp.Domain.Models;

public record TokenRequest(
    string GrantType,
    string? Code = null,
    string? CodeVerifier = null,
    string? RedirectUri = null,
    string? ClientId = null,
    string? ClientSecret = null,
    string? RefreshToken = null
);
