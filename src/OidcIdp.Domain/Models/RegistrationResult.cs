namespace OidcIdp.Domain.Models;

public record RegistrationResult(
    bool Success,
    Guid? UserId,
    string? Error,           // "username_taken", "email_taken", "password_mismatch", "validation_error"
    string? ErrorDescription
);
