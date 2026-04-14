using OidcIdp.Domain.Models;

namespace OidcIdp.Domain.Interfaces;

public interface IAuditLogger
{
    Task LogAsync(AuditEvent auditEvent, CancellationToken ct = default);
}
