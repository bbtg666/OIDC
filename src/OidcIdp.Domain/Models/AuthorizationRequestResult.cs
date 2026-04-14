namespace OidcIdp.Domain.Models;

public record AuthorizationRequestResult(
    bool IsValid,
    string? Error = null,
    string? ErrorDescription = null
);
