using System.ComponentModel.DataAnnotations.Schema;

namespace OidcIdp.Infrastructure.Data.Entities;

[Table("user_roles")]
public class UserRoleEntity
{
    [Column("user_id")]
    public Guid UserId { get; set; }

    [Column("role_id")]
    public Guid RoleId { get; set; }

    [Column("assigned_at")]
    public DateTimeOffset AssignedAt { get; set; } = DateTimeOffset.UtcNow;

    public UserEntity User { get; set; } = null!;
    public RoleEntity Role { get; set; } = null!;
}
