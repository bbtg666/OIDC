using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace OidcIdp.Infrastructure.Data.Entities;

[Table("users")]
public class UserEntity
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Column("username")]
    [MaxLength(255)]
    public string Username { get; set; } = string.Empty;

    [Column("email")]
    [MaxLength(255)]
    public string Email { get; set; } = string.Empty;

    [Column("email_verified")]
    public bool EmailVerified { get; set; } = false;

    [Column("password_hash")]
    [MaxLength(255)]
    public string PasswordHash { get; set; } = string.Empty;

    [Column("given_name")]
    [MaxLength(255)]
    public string? GivenName { get; set; }

    [Column("family_name")]
    [MaxLength(255)]
    public string? FamilyName { get; set; }

    [Column("picture_url")]
    public string? PictureUrl { get; set; }

    [Column("mfa_enabled")]
    public bool MfaEnabled { get; set; } = false;

    [Column("mfa_secret")]
    [MaxLength(255)]
    public string? MfaSecret { get; set; }

    [Column("is_active")]
    public bool IsActive { get; set; } = true;

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    [Column("updated_at")]
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<UserRoleEntity> UserRoles { get; set; } = new List<UserRoleEntity>();
    public ICollection<PasswordResetEntity> PasswordResets { get; set; } = new List<PasswordResetEntity>();
}
