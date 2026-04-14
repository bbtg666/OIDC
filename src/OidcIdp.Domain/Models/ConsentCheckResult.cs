namespace OidcIdp.Domain.Models;

public record ConsentCheckResult(
    bool RequiresConsent,
    string[] ScopesRequiringConsent
);
