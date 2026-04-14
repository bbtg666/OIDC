namespace OidcIdp.Domain.Models;

public record AuditEvent(
    string EventType,
    string? UserId,
    string? ClientId,
    string? IpAddress,
    string? Details,
    DateTimeOffset Timestamp
);
