namespace OidcIdp.Domain.Models;

public record Session(
    string SessionId,
    string UserId,
    string ClientId,
    string[] Scopes,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt
);
