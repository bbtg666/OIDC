using OidcIdp.Domain.Models;

namespace OidcIdp.Domain.Interfaces;

public interface IUserService
{
    Task<UserProfileResult?> GetProfileAsync(Guid userId, CancellationToken ct = default);
    Task<bool> UpdateProfileAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<UserListItem>> GetAllUsersAsync(CancellationToken ct = default);
    Task<bool> SetUserActiveAsync(Guid userId, bool isActive, CancellationToken ct = default);
    Task<bool> AssignRoleAsync(Guid userId, string roleName, CancellationToken ct = default);
    Task<bool> RemoveRoleAsync(Guid userId, string roleName, CancellationToken ct = default);
    Task<bool> AdminResetPasswordAsync(Guid userId, string newPassword, CancellationToken ct = default);
    Task<bool> HasRoleAsync(Guid userId, string roleName, CancellationToken ct = default);
}
