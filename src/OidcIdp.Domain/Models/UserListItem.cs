namespace OidcIdp.Domain.Models;

public record UserListItem(
    Guid UserId,
    string Username,
    string Email,
    bool EmailVerified,
    string? GivenName,
    string? FamilyName,
    string? PictureUrl,
    IReadOnlyList<string> Roles,
    bool IsActive,
    DateTimeOffset CreatedAt
);
