namespace OidcIdp.Domain.Models;

public record ResetPasswordResult(
    bool Success,
    string? Error,
    string? ErrorDescription
);
