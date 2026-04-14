namespace OidcIdp.Domain.Models;

public record TokenResponse(
    TokenSet? TokenSet = null,
    string? Error = null,
    string? ErrorDescription = null
);
