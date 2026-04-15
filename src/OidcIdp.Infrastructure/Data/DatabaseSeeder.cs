using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using OidcIdp.Infrastructure.Data.Entities;

namespace OidcIdp.Infrastructure.Data;

public static class DatabaseSeeder
{
    private static readonly Guid AdminUserId  = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid RegularUserId = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid AdminRoleId  = Guid.Parse("00000000-0000-0000-0002-000000000001");
    private static readonly Guid UserRoleId   = Guid.Parse("00000000-0000-0000-0002-000000000002");

    public static async Task SeedAsync(OidcDbContext context, IConfiguration configuration)
    {
        await context.Database.MigrateAsync();

        // DEV ONLY — all seed values read from config (env vars / user-secrets / appsettings).
        // See RUNNING.md for setup instructions.
        var seedConfig = new SeedConfig(configuration);
        await SeedCoreAsync(context, seedConfig);
    }

    /// <summary>
    /// TEST ONLY — seeds with fixed values for integration test containers.
    /// Never use in production.
    /// </summary>
    internal static async Task SeedAsync(OidcDbContext context)
    {
        await context.Database.MigrateAsync();
        // TEST ONLY — all values are throwaway, used only inside ephemeral test containers
        var testConfig = SeedConfig.ForTests();
        await SeedCoreAsync(context, testConfig);
    }

    private static async Task SeedCoreAsync(OidcDbContext context, SeedConfig cfg)
    {
        if (!await context.Users.AnyAsync())
        {
            context.Users.AddRange(
                new UserEntity
                {
                    Id = AdminUserId,
                    Username = cfg.AdminUsername,
                    Email = cfg.AdminEmail,
                    EmailVerified = true,
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword(cfg.UserPassword),
                    GivenName = cfg.AdminGivenName,
                    FamilyName = cfg.AdminFamilyName,
                    IsActive = true,
                    CreatedAt = DateTimeOffset.UtcNow,
                    UpdatedAt = DateTimeOffset.UtcNow
                },
                new UserEntity
                {
                    Id = RegularUserId,
                    Username = cfg.RegularUsername,
                    Email = cfg.RegularEmail,
                    EmailVerified = false,
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword(cfg.UserPassword),
                    GivenName = cfg.RegularGivenName,
                    FamilyName = cfg.RegularFamilyName,
                    IsActive = true,
                    CreatedAt = DateTimeOffset.UtcNow,
                    UpdatedAt = DateTimeOffset.UtcNow
                }
            );
        }

        if (!await context.Clients.AnyAsync())
        {
            context.Clients.AddRange(
                new ClientEntity
                {
                    Id = Guid.Parse("00000000-0000-0000-0001-000000000001"),
                    ClientId = cfg.ConfidentialClientId,
                    ClientSecretHash = BCrypt.Net.BCrypt.HashPassword(cfg.ConfidentialClientSecret),
                    ClientName = cfg.ConfidentialClientName,
                    ClientType = "confidential",
                    RedirectUris = cfg.ConfidentialRedirectUris,
                    AllowedScopes = new[] { "openid", "profile", "email", "offline_access" },
                    GrantTypes = new[] { "authorization_code", "refresh_token" },
                    RequireConsent = false, // First-party client — skip consent screen
                    IsActive = true,
                    CreatedAt = DateTimeOffset.UtcNow
                },
                new ClientEntity
                {
                    Id = Guid.Parse("00000000-0000-0000-0001-000000000002"),
                    ClientId = cfg.PublicClientId,
                    ClientSecretHash = null,
                    ClientName = cfg.PublicClientName,
                    ClientType = "public",
                    RedirectUris = cfg.PublicRedirectUris,
                    AllowedScopes = new[] { "openid", "profile", "email" },
                    GrantTypes = new[] { "authorization_code" },
                    RequireConsent = true, // Third-party client — show consent screen
                    IsActive = true,
                    CreatedAt = DateTimeOffset.UtcNow
                }
            );
        }

        await context.SaveChangesAsync();

        if (!await context.Roles.AnyAsync())
        {
            context.Roles.AddRange(
                new RoleEntity { Id = AdminRoleId, Name = "admin", CreatedAt = DateTimeOffset.UtcNow },
                new RoleEntity { Id = UserRoleId,  Name = "user",  CreatedAt = DateTimeOffset.UtcNow }
            );
            await context.SaveChangesAsync();
        }

        if (!await context.UserRoles.AnyAsync())
        {
            context.UserRoles.Add(new UserRoleEntity { UserId = AdminUserId,   RoleId = AdminRoleId, AssignedAt = DateTimeOffset.UtcNow });
            context.UserRoles.Add(new UserRoleEntity { UserId = RegularUserId, RoleId = UserRoleId,  AssignedAt = DateTimeOffset.UtcNow });
            await context.SaveChangesAsync();
        }
    }

    // ── Config helper ─────────────────────────────────────────────────────────

    private sealed class SeedConfig
    {
        // Admin user
        public string AdminUsername   { get; }
        public string AdminEmail      { get; }
        public string AdminGivenName  { get; }
        public string AdminFamilyName { get; }

        // Regular user
        public string RegularUsername   { get; }
        public string RegularEmail      { get; }
        public string RegularGivenName  { get; }
        public string RegularFamilyName { get; }

        // Shared password
        public string UserPassword { get; }

        // Confidential client
        public string   ConfidentialClientId     { get; }
        public string   ConfidentialClientSecret { get; }
        public string   ConfidentialClientName   { get; }
        public string[] ConfidentialRedirectUris { get; }

        // Public client
        public string   PublicClientId     { get; }
        public string   PublicClientName   { get; }
        public string[] PublicRedirectUris { get; }

        public SeedConfig(IConfiguration cfg)
        {
            AdminUsername   = Required(cfg, "Seed:AdminUser:Username");
            AdminEmail      = Required(cfg, "Seed:AdminUser:Email");
            AdminGivenName  = Required(cfg, "Seed:AdminUser:GivenName");
            AdminFamilyName = Required(cfg, "Seed:AdminUser:FamilyName");

            RegularUsername   = Required(cfg, "Seed:RegularUser:Username");
            RegularEmail      = Required(cfg, "Seed:RegularUser:Email");
            RegularGivenName  = Required(cfg, "Seed:RegularUser:GivenName");
            RegularFamilyName = Required(cfg, "Seed:RegularUser:FamilyName");

            UserPassword = Required(cfg, "Seed:DefaultUserPassword");

            ConfidentialClientId     = Required(cfg, "Seed:ConfidentialClient:ClientId");
            ConfidentialClientSecret = Required(cfg, "Seed:ConfidentialClientSecret");
            ConfidentialClientName   = Required(cfg, "Seed:ConfidentialClient:ClientName");
            ConfidentialRedirectUris = cfg.GetSection("Seed:ConfidentialClient:RedirectUris")
                                          .GetChildren().Select(c => c.Value ?? "").ToArray();

            PublicClientId     = Required(cfg, "Seed:PublicClient:ClientId");
            PublicClientName   = Required(cfg, "Seed:PublicClient:ClientName");
            PublicRedirectUris = cfg.GetSection("Seed:PublicClient:RedirectUris")
                                    .GetChildren().Select(c => c.Value ?? "").ToArray();
        }

        /// <summary>TEST ONLY — throwaway values for ephemeral test containers.</summary>
        public static SeedConfig ForTests() => new SeedConfig(
            adminUsername:   "test-admin",
            adminEmail:      "admin@test.local",
            adminGivenName:  "[admin-given]",
            adminFamilyName: "[admin-family]",
            regularUsername:   "test-user",
            regularEmail:      "user@test.local",
            regularGivenName:  "[user-given]",
            regularFamilyName: "[user-family]",
            userPassword:             "TestPassword123!",
            confidentialClientId:     "test-confidential-client",
            confidentialClientSecret: "test-client-secret",
            confidentialClientName:   "Test Confidential Client",
            confidentialRedirectUris: new[] { "https://app.example.com/callback" },
            publicClientId:     "test-public-client",
            publicClientName:   "Test Public Client",
            publicRedirectUris: new[] { "http://localhost:3000/callback" }
        );

        private SeedConfig(
            string adminUsername, string adminEmail, string adminGivenName, string adminFamilyName,
            string regularUsername, string regularEmail, string regularGivenName, string regularFamilyName,
            string userPassword,
            string confidentialClientId, string confidentialClientSecret, string confidentialClientName,
            string[] confidentialRedirectUris,
            string publicClientId, string publicClientName, string[] publicRedirectUris)
        {
            AdminUsername   = adminUsername;
            AdminEmail      = adminEmail;
            AdminGivenName  = adminGivenName;
            AdminFamilyName = adminFamilyName;

            RegularUsername   = regularUsername;
            RegularEmail      = regularEmail;
            RegularGivenName  = regularGivenName;
            RegularFamilyName = regularFamilyName;

            UserPassword = userPassword;

            ConfidentialClientId     = confidentialClientId;
            ConfidentialClientSecret = confidentialClientSecret;
            ConfidentialClientName   = confidentialClientName;
            ConfidentialRedirectUris = confidentialRedirectUris;

            PublicClientId     = publicClientId;
            PublicClientName   = publicClientName;
            PublicRedirectUris = publicRedirectUris;
        }

        private static string Required(IConfiguration cfg, string key) =>
            cfg[key] ?? throw new InvalidOperationException(
                $"'{key}' is not configured. See RUNNING.md for setup instructions.");
    }
}
