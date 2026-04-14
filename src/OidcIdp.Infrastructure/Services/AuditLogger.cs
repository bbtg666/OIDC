using System.Text.Json;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Data.Entities;

namespace OidcIdp.Infrastructure.Services;

public class AuditLogger : IAuditLogger
{
    private readonly OidcDbContext _db;

    public AuditLogger(OidcDbContext db)
    {
        _db = db;
    }

    public async Task LogAsync(AuditEvent auditEvent, CancellationToken ct = default)
    {
        var entity = new AuditLogEntity
        {
            EventType = auditEvent.EventType,
            UserId = auditEvent.UserId != null && Guid.TryParse(auditEvent.UserId, out var userId)
                ? userId
                : null,
            ClientId = auditEvent.ClientId,
            IpAddress = auditEvent.IpAddress,
            Details = auditEvent.Details != null
                ? JsonSerializer.Serialize(new { message = auditEvent.Details })
                : null,
            CreatedAt = auditEvent.Timestamp
        };

        _db.AuditLogs.Add(entity);
        await _db.SaveChangesAsync(ct);
    }
}
