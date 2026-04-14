namespace OidcIdp.Domain.Models;

public record TokenSet(
    string AccessToken,
    string IdToken,
    string? RefreshToken,
    int ExpiresIn,
    string TokenType = "Bearer"
);
