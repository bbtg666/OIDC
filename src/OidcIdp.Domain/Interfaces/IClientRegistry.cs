using OidcIdp.Domain.Models;

namespace OidcIdp.Domain.Interfaces;

public interface IClientRegistry
{
    Task<ClientRegistrationResponse> RegisterClientAsync(
        ClientRegistrationRequest request, CancellationToken ct = default);

    Task<OidcClient?> GetClientAsync(
        string clientId, CancellationToken ct = default);

    Task<bool> ValidateClientSecretAsync(
        string clientId, string clientSecret, CancellationToken ct = default);

    bool IsRedirectUriAllowed(OidcClient client, string redirectUri);
}
