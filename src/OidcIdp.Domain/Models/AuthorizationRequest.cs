namespace OidcIdp.Domain.Models;

public record AuthorizationRequest(
    string ResponseType,
    string ClientId,
    string RedirectUri,
    string Scope,
    string? State,
    string? Nonce,
    string? CodeChallenge,
    string? CodeChallengeMethod
);
