using Microsoft.EntityFrameworkCore;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Services;

namespace OidcIdp.UnitTests;

public class AuditLoggerTests
{
    private static OidcDbContext CreateInMemoryDb(string dbName)
    {
        var options = new DbContextOptionsBuilder<OidcDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new OidcDbContext(options);
    }

    [Fact]
    public async Task LogAsync_LoginSuccess_CreatesAuditEntry()
    {
        using var db = CreateInMemoryDb(nameof(LogAsync_LoginSuccess_CreatesAuditEntry));
        var logger = new AuditLogger(db);

        await logger.LogAsync(new AuditEvent(
            EventType: "login_success",
            UserId: Guid.NewGuid().ToString(),
            ClientId: "client-1",
            IpAddress: "127.0.0.1",
            Details: "User logged in",
            Timestamp: DateTimeOffset.UtcNow
        ));

        Assert.Single(db.AuditLogs);
        Assert.Equal("login_success", db.AuditLogs.First().EventType);
    }

    [Fact]
    public async Task LogAsync_LoginFailure_CreatesAuditEntry()
    {
        using var db = CreateInMemoryDb(nameof(LogAsync_LoginFailure_CreatesAuditEntry));
        var logger = new AuditLogger(db);

        await logger.LogAsync(new AuditEvent(
            EventType: "login_failure",
            UserId: null,
            ClientId: "client-1",
            IpAddress: "192.168.1.1",
            Details: "Invalid credentials",
            Timestamp: DateTimeOffset.UtcNow
        ));

        Assert.Single(db.AuditLogs);
        Assert.Equal("login_failure", db.AuditLogs.First().EventType);
        Assert.Null(db.AuditLogs.First().UserId);
    }

    [Fact]
    public async Task LogAsync_TokenIssued_CreatesAuditEntry()
    {
        using var db = CreateInMemoryDb(nameof(LogAsync_TokenIssued_CreatesAuditEntry));
        var logger = new AuditLogger(db);

        await logger.LogAsync(new AuditEvent(
            EventType: "token_issued",
            UserId: Guid.NewGuid().ToString(),
            ClientId: "client-1",
            IpAddress: null,
            Details: "access_token issued",
            Timestamp: DateTimeOffset.UtcNow
        ));

        Assert.Equal("token_issued", db.AuditLogs.First().EventType);
    }

    [Fact]
    public async Task LogAsync_TokenRevoked_CreatesAuditEntry()
    {
        using var db = CreateInMemoryDb(nameof(LogAsync_TokenRevoked_CreatesAuditEntry));
        var logger = new AuditLogger(db);

        await logger.LogAsync(new AuditEvent(
            EventType: "token_revoked",
            UserId: Guid.NewGuid().ToString(),
            ClientId: "client-1",
            IpAddress: null,
            Details: "refresh_token revoked",
            Timestamp: DateTimeOffset.UtcNow
        ));

        Assert.Equal("token_revoked", db.AuditLogs.First().EventType);
    }

    [Fact]
    public async Task LogAsync_Logout_CreatesAuditEntry()
    {
        using var db = CreateInMemoryDb(nameof(LogAsync_Logout_CreatesAuditEntry));
        var logger = new AuditLogger(db);

        await logger.LogAsync(new AuditEvent(
            EventType: "logout",
            UserId: Guid.NewGuid().ToString(),
            ClientId: null,
            IpAddress: "10.0.0.1",
            Details: "User logged out",
            Timestamp: DateTimeOffset.UtcNow
        ));

        Assert.Equal("logout", db.AuditLogs.First().EventType);
    }
}
