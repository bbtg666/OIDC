namespace OidcIdp.Domain.Models;

public record UserProfileResult(
    Guid UserId,
    string Username,
    string Email,
    bool EmailVerified,
    string? GivenName,
    string? FamilyName,
    string? PictureUrl,
    IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt
);
