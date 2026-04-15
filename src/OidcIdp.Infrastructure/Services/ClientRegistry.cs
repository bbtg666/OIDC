using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Data.Entities;

namespace OidcIdp.Infrastructure.Services;

public class ClientRegistry : IClientRegistry
{
    private readonly OidcDbContext _db;

    public ClientRegistry(OidcDbContext db)
    {
        _db = db;
    }

    public async Task<ClientRegistrationResponse> RegisterClientAsync(
        ClientRegistrationRequest request, CancellationToken ct = default)
    {
        // Validate required fields
        if (string.IsNullOrWhiteSpace(request.ClientName))
            throw new ArgumentException("client_name is required", nameof(request));

        if (request.RedirectUris == null || request.RedirectUris.Length == 0)
            throw new ArgumentException("redirect_uris is required", nameof(request));

        var clientId = Guid.NewGuid().ToString();
        string? clientSecret = null;
        string? clientSecretHash = null;

        if (request.ClientType == "confidential")
        {
            // Generate random secret >= 32 chars (base64 of 32 bytes = 44 chars)
            var secretBytes = RandomNumberGenerator.GetBytes(32);
            clientSecret = Convert.ToBase64String(secretBytes);
            clientSecretHash = BCrypt.Net.BCrypt.HashPassword(clientSecret);
        }

        var entity = new ClientEntity
        {
            ClientId = clientId,
            ClientSecretHash = clientSecretHash,
            ClientName = request.ClientName,
            ClientType = request.ClientType,
            RedirectUris = request.RedirectUris,
            AllowedScopes = request.AllowedScopes ?? new[] { "openid" },
            GrantTypes = request.GrantTypes ?? new[] { "authorization_code" },
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _db.Clients.Add(entity);
        await _db.SaveChangesAsync(ct);

        return new ClientRegistrationResponse(
            ClientId: clientId,
            ClientSecret: clientSecret, // Only returned once at registration
            ClientName: request.ClientName,
            ClientType: request.ClientType,
            RedirectUris: request.RedirectUris
        );
    }

    public async Task<OidcClient?> GetClientAsync(string clientId, CancellationToken ct = default)
    {
        var entity = await _db.Clients
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.ClientId == clientId && c.IsActive, ct);

        if (entity == null) return null;

        return new OidcClient(
            ClientId: entity.ClientId,
            ClientName: entity.ClientName,
            ClientType: entity.ClientType,
            RedirectUris: entity.RedirectUris,
            AllowedScopes: entity.AllowedScopes,
            GrantTypes: entity.GrantTypes,
            RequireConsent: entity.RequireConsent
        );
    }

    public async Task<bool> ValidateClientSecretAsync(
        string clientId, string clientSecret, CancellationToken ct = default)
    {
        var entity = await _db.Clients
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.ClientId == clientId && c.IsActive, ct);

        if (entity == null || string.IsNullOrEmpty(entity.ClientSecretHash))
            return false;

        return BCrypt.Net.BCrypt.Verify(clientSecret, entity.ClientSecretHash);
    }

    public bool IsRedirectUriAllowed(OidcClient client, string redirectUri)
    {
        return client.RedirectUris.Contains(redirectUri, StringComparer.Ordinal);
    }
}
