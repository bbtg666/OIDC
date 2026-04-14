using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace OidcIdp.Infrastructure.Data.Entities;

[Table("failed_login_attempts")]
public class FailedLoginAttemptEntity
{
    [Key]
    [Column("id")]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public long Id { get; set; }

    [Column("username")]
    [MaxLength(255)]
    public string Username { get; set; } = string.Empty;

    [Column("ip_address")]
    [MaxLength(45)]
    public string? IpAddress { get; set; }

    [Column("attempted_at")]
    public DateTimeOffset AttemptedAt { get; set; } = DateTimeOffset.UtcNow;
}
