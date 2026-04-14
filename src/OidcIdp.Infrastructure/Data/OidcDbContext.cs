using Microsoft.EntityFrameworkCore;
using OidcIdp.Infrastructure.Data.Entities;

namespace OidcIdp.Infrastructure.Data;

public class OidcDbContext : DbContext
{
    public OidcDbContext(DbContextOptions<OidcDbContext> options) : base(options) { }

    public DbSet<UserEntity> Users => Set<UserEntity>();
    public DbSet<ClientEntity> Clients => Set<ClientEntity>();
    public DbSet<ConsentEntity> Consents => Set<ConsentEntity>();
    public DbSet<AuditLogEntity> AuditLogs => Set<AuditLogEntity>();
    public DbSet<FailedLoginAttemptEntity> FailedLoginAttempts => Set<FailedLoginAttemptEntity>();
    public DbSet<RoleEntity> Roles => Set<RoleEntity>();
    public DbSet<UserRoleEntity> UserRoles => Set<UserRoleEntity>();
    public DbSet<PasswordResetEntity> PasswordResets => Set<PasswordResetEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Users
        modelBuilder.Entity<UserEntity>(e =>
        {
            e.HasIndex(u => u.Username).IsUnique();
            e.HasIndex(u => u.Email).IsUnique();
        });

        // Clients
        modelBuilder.Entity<ClientEntity>(e =>
        {
            e.HasIndex(c => c.ClientId).IsUnique();
            e.Property(c => c.RedirectUris).HasColumnType("text[]");
            e.Property(c => c.AllowedScopes).HasColumnType("text[]");
            e.Property(c => c.GrantTypes).HasColumnType("text[]");
        });

        // Consents
        modelBuilder.Entity<ConsentEntity>(e =>
        {
            e.HasIndex(c => new { c.UserId, c.ClientId }).IsUnique();
            e.Property(c => c.Scopes).HasColumnType("text[]");
            e.HasOne(c => c.User)
             .WithMany()
             .HasForeignKey(c => c.UserId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // AuditLogs
        modelBuilder.Entity<AuditLogEntity>(e =>
        {
            e.HasIndex(a => a.UserId);
            e.HasIndex(a => a.EventType);
            e.HasIndex(a => a.CreatedAt);
        });

        // FailedLoginAttempts
        modelBuilder.Entity<FailedLoginAttemptEntity>(e =>
        {
            e.HasIndex(f => new { f.Username, f.AttemptedAt });
        });

        // Roles
        modelBuilder.Entity<RoleEntity>(e =>
        {
            e.HasIndex(r => r.Name).IsUnique();
        });

        // UserRoles — composite PK
        modelBuilder.Entity<UserRoleEntity>(e =>
        {
            e.HasKey(ur => new { ur.UserId, ur.RoleId });

            e.HasOne(ur => ur.User)
             .WithMany(u => u.UserRoles)
             .HasForeignKey(ur => ur.UserId)
             .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(ur => ur.Role)
             .WithMany(r => r.UserRoles)
             .HasForeignKey(ur => ur.RoleId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // PasswordResets
        modelBuilder.Entity<PasswordResetEntity>(e =>
        {
            e.HasIndex(p => p.TokenHash);
            e.HasIndex(p => p.UserId);

            e.HasOne(p => p.User)
             .WithMany(u => u.PasswordResets)
             .HasForeignKey(p => p.UserId)
             .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
