namespace OidcIdp.IntegrationTests;

/// <summary>
/// TEST ONLY — mirrors the values in DatabaseSeeder.SeedConfig.ForTests().
/// These are throwaway credentials used exclusively in ephemeral test containers.
/// Never use in production.
/// </summary>
internal static class TestCredentials
{
    public const string AdminUsername   = "test-admin";
    public const string AdminEmail      = "admin@test.local";
    public const string RegularUsername = "test-user";
    public const string RegularEmail    = "user@test.local";
    public const string UserPassword    = "TestPassword123!";

    public const string ConfidentialClientId     = "test-confidential-client";
    public const string ConfidentialClientSecret = "test-client-secret";
    public const string PublicClientId           = "test-public-client";
}
