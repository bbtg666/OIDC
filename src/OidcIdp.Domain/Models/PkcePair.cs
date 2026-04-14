namespace OidcIdp.Domain.Models;

public record PkcePair(
    string CodeVerifier,
    string CodeChallenge
);
