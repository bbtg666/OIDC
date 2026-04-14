using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace OidcIdp.Infrastructure.Data.Entities;

[Table("consents")]
public class ConsentEntity
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Column("user_id")]
    public Guid UserId { get; set; }

    [Column("client_id")]
    [MaxLength(255)]
    public string ClientId { get; set; } = string.Empty;

    [Column("scopes")]
    public string[] Scopes { get; set; } = Array.Empty<string>();

    [Column("granted_at")]
    public DateTimeOffset GrantedAt { get; set; } = DateTimeOffset.UtcNow;

    public UserEntity? User { get; set; }
}
