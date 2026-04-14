using Microsoft.EntityFrameworkCore;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Data.Entities;
using StackExchange.Redis;

namespace OidcIdp.Infrastructure.Services;

public class CredentialValidator : ICredentialValidator
{
    private readonly OidcDbContext _db;
    private readonly IDatabase _redis;
    private const int MaxFailedAttempts = 5;
    private const int LockoutWindowMinutes = 10;
    private const int LockoutDurationMinutes = 15;

    public CredentialValidator(OidcDbContext db, IConnectionMultiplexer redis)
    {
        _db = db;
        _redis = redis.GetDatabase();
    }

    public async Task<CredentialValidationResult> ValidateAsync(
        string username, string password, CancellationToken ct = default)
    {
        // Check lockout first
        var lockStatus = await GetLockStatusAsync(username, ct);
        if (lockStatus.IsLocked)
        {
            return new CredentialValidationResult(
                IsValid: false,
                Error: "account_locked"
            );
        }

        var user = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == username && u.IsActive, ct);

        if (user == null)
        {
            await RecordFailedAttemptAsync(username, ct);
            return new CredentialValidationResult(IsValid: false, Error: "invalid_credentials");
        }

        var passwordValid = BCrypt.Net.BCrypt.Verify(password, user.PasswordHash);

        if (!passwordValid)
        {
            await RecordFailedAttemptAsync(username, ct);

            // Check if we should lock now
            var newLockStatus = await GetLockStatusAsync(username, ct);
            if (newLockStatus.IsLocked)
            {
                return new CredentialValidationResult(IsValid: false, Error: "account_locked");
            }

            return new CredentialValidationResult(IsValid: false, Error: "invalid_credentials");
        }

        // Successful login - clear failed attempts
        await _redis.KeyDeleteAsync($"lockout:{username}");

        return new CredentialValidationResult(
            IsValid: true,
            UserId: user.Id.ToString(),
            RequiresMfa: user.MfaEnabled
        );
    }

    public async Task<LockStatus> GetLockStatusAsync(string username, CancellationToken ct = default)
    {
        var lockKey = $"lockout:{username}";
        var lockValue = await _redis.StringGetAsync(lockKey);

        if (lockValue.HasValue && int.TryParse(lockValue, out var attempts) && attempts >= MaxFailedAttempts)
        {
            var ttl = await _redis.KeyTimeToLiveAsync(lockKey);
            var unlocksAt = ttl.HasValue
                ? DateTimeOffset.UtcNow.Add(ttl.Value)
                : DateTimeOffset.UtcNow.AddMinutes(LockoutDurationMinutes);

            return new LockStatus(IsLocked: true, UnlocksAt: unlocksAt, FailedAttempts: attempts);
        }

        // Count recent failures from PostgreSQL
        var windowStart = DateTimeOffset.UtcNow.AddMinutes(-LockoutWindowMinutes);
        var recentFailures = await _db.FailedLoginAttempts
            .CountAsync(f => f.Username == username && f.AttemptedAt >= windowStart, ct);

        return new LockStatus(IsLocked: false, FailedAttempts: recentFailures);
    }

    public async Task RecordFailedAttemptAsync(string username, CancellationToken ct = default)
    {
        // Record in PostgreSQL
        _db.FailedLoginAttempts.Add(new FailedLoginAttemptEntity
        {
            Username = username,
            AttemptedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(ct);

        // Count recent failures
        var windowStart = DateTimeOffset.UtcNow.AddMinutes(-LockoutWindowMinutes);
        var recentFailures = await _db.FailedLoginAttempts
            .CountAsync(f => f.Username == username && f.AttemptedAt >= windowStart, ct);

        // Update Redis counter
        var lockKey = $"lockout:{username}";
        await _redis.StringSetAsync(lockKey, recentFailures, TimeSpan.FromMinutes(LockoutDurationMinutes));
    }
}
