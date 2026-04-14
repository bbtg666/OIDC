namespace OidcIdp.Domain.Models;

public record LockStatus(
    bool IsLocked,
    DateTimeOffset? UnlocksAt = null,
    int FailedAttempts = 0
);
