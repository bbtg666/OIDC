namespace OidcIdp.Domain.Models;

public record ConsentContext(
    string UserId,
    string ClientId,
    string RedirectUri,
    string Scope,
    string? State,
    string? Nonce,
    string? CodeChallenge,
    string? CodeChallengeMethod
);
