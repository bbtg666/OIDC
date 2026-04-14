using Microsoft.EntityFrameworkCore;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Data.Entities;

namespace OidcIdp.Infrastructure.Services;

public class UserService : IUserService
{
    private readonly OidcDbContext _context;

    public UserService(OidcDbContext context)
    {
        _context = context;
    }

    public async Task<UserProfileResult?> GetProfileAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _context.Users
            .Include(u => u.UserRoles)
            .ThenInclude(ur => ur.Role)
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null)
            return null;

        var roles = user.UserRoles
            .Select(ur => ur.Role.Name)
            .OrderBy(n => n)
            .ToList();

        return new UserProfileResult(
            UserId: user.Id,
            Username: user.Username,
            Email: user.Email,
            EmailVerified: user.EmailVerified,
            GivenName: user.GivenName,
            FamilyName: user.FamilyName,
            PictureUrl: user.PictureUrl,
            Roles: roles,
            CreatedAt: user.CreatedAt,
            UpdatedAt: user.UpdatedAt
        );
    }

    public async Task<bool> UpdateProfileAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct = default)
    {
        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null)
            return false;

        user.GivenName = request.GivenName;
        user.FamilyName = request.FamilyName;
        user.PictureUrl = request.PictureUrl;
        user.UpdatedAt = DateTimeOffset.UtcNow;

        await _context.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<UserListItem>> GetAllUsersAsync(CancellationToken ct = default)
    {
        var users = await _context.Users
            .Include(u => u.UserRoles)
            .ThenInclude(ur => ur.Role)
            .OrderBy(u => u.Username)
            .ToListAsync(ct);

        return users.Select(u => new UserListItem(
            UserId: u.Id,
            Username: u.Username,
            Email: u.Email,
            EmailVerified: u.EmailVerified,
            GivenName: u.GivenName,
            FamilyName: u.FamilyName,
            PictureUrl: u.PictureUrl,
            Roles: u.UserRoles.Select(ur => ur.Role.Name).OrderBy(n => n).ToList(),
            IsActive: u.IsActive,
            CreatedAt: u.CreatedAt
        )).ToList();
    }

    public async Task<bool> SetUserActiveAsync(Guid userId, bool isActive, CancellationToken ct = default)
    {
        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null)
            return false;

        user.IsActive = isActive;
        user.UpdatedAt = DateTimeOffset.UtcNow;

        await _context.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> AssignRoleAsync(Guid userId, string roleName, CancellationToken ct = default)
    {
        var user = await _context.Users
            .Include(u => u.UserRoles)
            .ThenInclude(ur => ur.Role)
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null)
            return false;

        var role = await _context.Roles
            .FirstOrDefaultAsync(r => r.Name == roleName, ct);

        if (role is null)
            return false;

        // Idempotent: if already has role, return true
        var alreadyAssigned = user.UserRoles.Any(ur => ur.RoleId == role.Id);
        if (alreadyAssigned)
            return true;

        _context.UserRoles.Add(new UserRoleEntity
        {
            UserId = userId,
            RoleId = role.Id,
            AssignedAt = DateTimeOffset.UtcNow
        });

        await _context.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> RemoveRoleAsync(Guid userId, string roleName, CancellationToken ct = default)
    {
        var userRole = await _context.UserRoles
            .Include(ur => ur.Role)
            .FirstOrDefaultAsync(ur => ur.UserId == userId && ur.Role.Name == roleName, ct);

        if (userRole is null)
            return false;

        _context.UserRoles.Remove(userRole);
        await _context.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> AdminResetPasswordAsync(Guid userId, string newPassword, CancellationToken ct = default)
    {
        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null)
            return false;

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
        user.UpdatedAt = DateTimeOffset.UtcNow;

        await _context.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> HasRoleAsync(Guid userId, string roleName, CancellationToken ct = default)
    {
        return await _context.UserRoles
            .Include(ur => ur.Role)
            .AnyAsync(ur => ur.UserId == userId && ur.Role.Name == roleName, ct);
    }
}
