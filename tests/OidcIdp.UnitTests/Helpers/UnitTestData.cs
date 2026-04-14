namespace OidcIdp.UnitTests.Helpers;

/// <summary>
/// TEST ONLY — centralized dummy data for unit tests.
/// All values are clearly fake placeholders; never used in production.
/// </summary>
internal static class UnitTestData
{
    // Users
    public const string AdminUsername   = "test-admin-user";
    public const string AdminEmail      = "admin@unit.test";
    public const string AdminGivenName  = "[admin-given]";
    public const string AdminFamilyName = "[admin-family]";

    public const string RegularUsername   = "test-regular-user";
    public const string RegularEmail      = "regular@unit.test";
    public const string RegularGivenName  = "[regular-given]";
    public const string RegularFamilyName = "[regular-family]";

    // Passwords — dummy, unit test only
    public const string ValidPassword   = "UnitTestPass1!";
    public const string InvalidPassword = "WrongPassword!";
}
