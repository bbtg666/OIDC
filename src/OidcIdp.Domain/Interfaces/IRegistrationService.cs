using OidcIdp.Domain.Models;

namespace OidcIdp.Domain.Interfaces;

public interface IRegistrationService
{
    Task<RegistrationResult> RegisterAsync(RegisterRequest request, CancellationToken ct = default);
}
