namespace OidcIdp.Domain.Models;

public record RegisterRequest(
    string Username,
    string Email,
    string Password,
    string ConfirmPassword,
    string? GivenName,
    string? FamilyName
);
