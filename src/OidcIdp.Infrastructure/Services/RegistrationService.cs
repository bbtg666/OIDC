using Microsoft.EntityFrameworkCore;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Data.Entities;

namespace OidcIdp.Infrastructure.Services;

public class RegistrationService : IRegistrationService
{
    private readonly OidcDbContext _context;
    private readonly IAuditLogger _auditLogger;

    public RegistrationService(OidcDbContext context, IAuditLogger auditLogger)
    {
        _context = context;
        _auditLogger = auditLogger;
    }

    public async Task<RegistrationResult> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        // Validate: username not already taken
        var usernameTaken = await _context.Users
            .AnyAsync(u => u.Username == request.Username, ct);
        if (usernameTaken)
        {
            return new RegistrationResult(
                Success: false,
                UserId: null,
                Error: "username_taken",
                ErrorDescription: $"Username '{request.Username}' is already taken."
            );
        }

        // Validate: email not already taken
        var emailTaken = await _context.Users
            .AnyAsync(u => u.Email == request.Email, ct);
        if (emailTaken)
        {
            return new RegistrationResult(
                Success: false,
                UserId: null,
                Error: "email_taken",
                ErrorDescription: $"Email '{request.Email}' is already registered."
            );
        }

        // Validate: password >= 8 characters
        if (request.Password.Length < 8)
        {
            return new RegistrationResult(
                Success: false,
                UserId: null,
                Error: "validation_error",
                ErrorDescription: "Password must be at least 8 characters long."
            );
        }

        // Validate: password == confirmPassword
        if (request.Password != request.ConfirmPassword)
        {
            return new RegistrationResult(
                Success: false,
                UserId: null,
                Error: "password_mismatch",
                ErrorDescription: "Password and confirm password do not match."
            );
        }

        // Hash password with BCrypt
        var passwordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);

        // Create UserEntity
        var newUser = new UserEntity
        {
            Id = Guid.NewGuid(),
            Username = request.Username,
            Email = request.Email,
            PasswordHash = passwordHash,
            GivenName = request.GivenName,
            FamilyName = request.FamilyName,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };

        _context.Users.Add(newUser);

        // Assign default role "user" if it exists
        var userRole = await _context.Roles
            .FirstOrDefaultAsync(r => r.Name == "user", ct);

        if (userRole is not null)
        {
            _context.UserRoles.Add(new UserRoleEntity
            {
                UserId = newUser.Id,
                RoleId = userRole.Id,
                AssignedAt = DateTimeOffset.UtcNow
            });
        }

        await _context.SaveChangesAsync(ct);

        // Log audit event
        await _auditLogger.LogAsync(new AuditEvent(
            EventType: "user_registered",
            UserId: newUser.Id.ToString(),
            ClientId: null,
            IpAddress: null,
            Details: $"User '{request.Username}' registered",
            Timestamp: DateTimeOffset.UtcNow
        ), ct);

        return new RegistrationResult(
            Success: true,
            UserId: newUser.Id,
            Error: null,
            ErrorDescription: null
        );
    }
}
