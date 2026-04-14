using Microsoft.EntityFrameworkCore;
using OidcIdp.Infrastructure.Data.Entities;

namespace OidcIdp.Infrastructure.Data;

public static class DatabaseSeeder
{
    private static readonly Guid AliceId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid BobId = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid AdminRoleId = Guid.Parse("00000000-0000-0000-0002-000000000001");
    private static readonly Guid UserRoleId = Guid.Parse("00000000-0000-0000-0002-000000000002");

    public static async Task SeedAsync(OidcDbContext context)
    {
        await context.Database.MigrateAsync();

        // Seed users if none exist
        if (!await context.Users.AnyAsync())
        {
            context.Users.AddRange(
                new UserEntity
                {
                    Id = AliceId,
                    Username = "alice",
                    Email = "alice@example.com",
                    EmailVerified = true,
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword("Password123!"),
                    GivenName = "Alice",
                    FamilyName = "Smith",
                    IsActive = true,
                    CreatedAt = DateTimeOffset.UtcNow,
                    UpdatedAt = DateTimeOffset.UtcNow
                },
                new UserEntity
                {
                    Id = BobId,
                    Username = "bob",
                    Email = "bob@example.com",
                    EmailVerified = false,
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword("Password123!"),
                    GivenName = "Bob",
                    FamilyName = "Jones",
                    IsActive = true,
                    CreatedAt = DateTimeOffset.UtcNow,
                    UpdatedAt = DateTimeOffset.UtcNow
                }
            );
        }

        // Seed clients if none exist
        if (!await context.Clients.AnyAsync())
        {
            context.Clients.AddRange(
                // Confidential client (server-side web app)
                new ClientEntity
                {
                    Id = Guid.Parse("00000000-0000-0000-0001-000000000001"),
                    ClientId = "confidential-client",
                    ClientSecretHash = BCrypt.Net.BCrypt.HashPassword("super-secret-value-for-testing"),
                    ClientName = "Test Confidential Client",
                    ClientType = "confidential",
                    RedirectUris = new[] { "https://app.example.com/callback", "https://app.example.com/silent-renew" },
                    AllowedScopes = new[] { "openid", "profile", "email", "offline_access" },
                    GrantTypes = new[] { "authorization_code", "refresh_token" },
                    IsActive = true,
                    CreatedAt = DateTimeOffset.UtcNow
                },
                // Public client (SPA)
                new ClientEntity
                {
                    Id = Guid.Parse("00000000-0000-0000-0001-000000000002"),
                    ClientId = "public-spa-client",
                    ClientSecretHash = null, // public clients have no secret
                    ClientName = "Test Public SPA Client",
                    ClientType = "public",
                    RedirectUris = new[] { "http://localhost:3000/callback", "http://localhost:3000/silent-renew" },
                    AllowedScopes = new[] { "openid", "profile", "email" },
                    GrantTypes = new[] { "authorization_code" },
                    IsActive = true,
                    CreatedAt = DateTimeOffset.UtcNow
                }
            );
        }

        await context.SaveChangesAsync();

        // Seed default roles
        if (!await context.Roles.AnyAsync())
        {
            context.Roles.AddRange(
                new RoleEntity
                {
                    Id = AdminRoleId,
                    Name = "admin",
                    CreatedAt = DateTimeOffset.UtcNow
                },
                new RoleEntity
                {
                    Id = UserRoleId,
                    Name = "user",
                    CreatedAt = DateTimeOffset.UtcNow
                }
            );
            await context.SaveChangesAsync();
        }

        // Seed user-role assignments
        if (!await context.UserRoles.AnyAsync())
        {
            // alice → admin
            context.UserRoles.Add(new UserRoleEntity
            {
                UserId = AliceId,
                RoleId = AdminRoleId,
                AssignedAt = DateTimeOffset.UtcNow
            });

            // bob → user
            context.UserRoles.Add(new UserRoleEntity
            {
                UserId = BobId,
                RoleId = UserRoleId,
                AssignedAt = DateTimeOffset.UtcNow
            });

            await context.SaveChangesAsync();
        }
    }
}
