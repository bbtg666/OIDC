namespace OidcIdp.Domain.Models;

public record CredentialValidationResult(
    bool IsValid,
    string? UserId = null,
    string? Error = null,
    bool RequiresMfa = false
);
