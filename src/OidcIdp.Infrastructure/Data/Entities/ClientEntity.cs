using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace OidcIdp.Infrastructure.Data.Entities;

[Table("clients")]
public class ClientEntity
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Column("client_id")]
    [MaxLength(255)]
    public string ClientId { get; set; } = string.Empty;

    [Column("client_secret_hash")]
    [MaxLength(255)]
    public string? ClientSecretHash { get; set; }

    [Column("client_name")]
    [MaxLength(255)]
    public string ClientName { get; set; } = string.Empty;

    [Column("client_type")]
    [MaxLength(50)]
    public string ClientType { get; set; } = "confidential";

    [Column("redirect_uris")]
    public string[] RedirectUris { get; set; } = Array.Empty<string>();

    [Column("allowed_scopes")]
    public string[] AllowedScopes { get; set; } = new[] { "openid" };

    [Column("grant_types")]
    public string[] GrantTypes { get; set; } = new[] { "authorization_code" };

    [Column("require_consent")]
    public bool RequireConsent { get; set; } = true;

    [Column("is_active")]
    public bool IsActive { get; set; } = true;

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
