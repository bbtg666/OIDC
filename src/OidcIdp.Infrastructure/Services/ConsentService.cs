using Microsoft.EntityFrameworkCore;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Data.Entities;

namespace OidcIdp.Infrastructure.Services;

public class ConsentService : IConsentService
{
    private readonly OidcDbContext _db;
    private static readonly string[] AlwaysGrantedScopes = { "openid" };

    public ConsentService(OidcDbContext db)
    {
        _db = db;
    }

    public async Task<ConsentCheckResult> CheckConsentAsync(
        string userId, string clientId, IEnumerable<string> requestedScopes,
        CancellationToken ct = default)
    {
        var requested = requestedScopes.ToArray();

        // openid scope never requires explicit consent
        var scopesNeedingConsent = requested
            .Where(s => !AlwaysGrantedScopes.Contains(s))
            .ToArray();

        if (scopesNeedingConsent.Length == 0)
        {
            return new ConsentCheckResult(RequiresConsent: false, ScopesRequiringConsent: Array.Empty<string>());
        }

        // Check existing consent
        if (!Guid.TryParse(userId, out var userGuid))
        {
            return new ConsentCheckResult(RequiresConsent: true, ScopesRequiringConsent: scopesNeedingConsent);
        }

        var existingConsent = await _db.Consents
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.UserId == userGuid && c.ClientId == clientId, ct);

        if (existingConsent == null)
        {
            return new ConsentCheckResult(RequiresConsent: true, ScopesRequiringConsent: scopesNeedingConsent);
        }

        // Incremental consent: only require consent for new scopes
        var alreadyGranted = existingConsent.Scopes;
        var newScopes = scopesNeedingConsent.Except(alreadyGranted).ToArray();

        if (newScopes.Length == 0)
        {
            return new ConsentCheckResult(RequiresConsent: false, ScopesRequiringConsent: Array.Empty<string>());
        }

        return new ConsentCheckResult(RequiresConsent: true, ScopesRequiringConsent: newScopes);
    }

    public async Task SaveConsentAsync(
        string userId, string clientId, IEnumerable<string> grantedScopes,
        CancellationToken ct = default)
    {
        if (!Guid.TryParse(userId, out var userGuid))
            throw new ArgumentException("Invalid userId format", nameof(userId));

        var scopes = grantedScopes.ToArray();

        var existing = await _db.Consents
            .FirstOrDefaultAsync(c => c.UserId == userGuid && c.ClientId == clientId, ct);

        if (existing == null)
        {
            _db.Consents.Add(new ConsentEntity
            {
                UserId = userGuid,
                ClientId = clientId,
                Scopes = scopes,
                GrantedAt = DateTimeOffset.UtcNow
            });
        }
        else
        {
            // Merge scopes (union of existing + new)
            existing.Scopes = existing.Scopes.Union(scopes).ToArray();
            existing.GrantedAt = DateTimeOffset.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
    }
}
