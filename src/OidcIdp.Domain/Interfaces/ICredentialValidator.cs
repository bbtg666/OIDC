using OidcIdp.Domain.Models;

namespace OidcIdp.Domain.Interfaces;

public interface ICredentialValidator
{
    Task<CredentialValidationResult> ValidateAsync(
        string username, string password, CancellationToken ct = default);

    Task<LockStatus> GetLockStatusAsync(
        string username, CancellationToken ct = default);

    Task RecordFailedAttemptAsync(
        string username, CancellationToken ct = default);
}
