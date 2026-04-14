namespace OidcIdp.Domain.Models;

public record IdTokenClaims(
    string Iss,
    string Sub,
    string Aud,
    long Exp,
    long Iat,
    string? Nonce,
    string? Name,
    string? Email,
    bool? EmailVerified
);
