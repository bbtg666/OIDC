namespace OidcIdp.Domain.Models;

public record UpdateProfileRequest(
    string? GivenName,
    string? FamilyName,
    string? PictureUrl
);
