using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Services;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace OidcIdp.IntegrationTests;

/// <summary>
/// Integration tests for the registration → login → profile flow.
/// Validates Requirements 13.1, 13.2, 13.4, 11.1
/// </summary>
public class RegistrationFlowTests : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private RedisContainer? _redis;
    private OidcDbContext? _db;
    private StackExchange.Redis.IConnectionMultiplexer? _redisConn;

    private IRegistrationService? _registrationService;
    private ICredentialValidator? _credentialValidator;
    private ISessionService? _sessionService;
    private IUserService? _userService;

    public async Task InitializeAsync()
    {
        _postgres = TestcontainersConfiguration.CreatePostgresBuilder().Build();
        _redis = TestcontainersConfiguration.CreateRedisBuilder().Build();

        await _postgres.StartAsync();
        await _redis.StartAsync();

        var options = new DbContextOptionsBuilder<OidcDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

        _db = new OidcDbContext(options);
        await _db.Database.MigrateAsync();

        // Seed roles so RegistrationService can assign the "user" role
        await DatabaseSeeder.SeedAsync(_db);

        _redisConn = StackExchange.Redis.ConnectionMultiplexer.Connect(_redis.GetConnectionString());

        var auditLogger = new AuditLogger(_db);
        _registrationService = new RegistrationService(_db, auditLogger);
        _credentialValidator = new CredentialValidator(_db, _redisConn);
        _sessionService = new SessionService(_redisConn);
        _userService = new UserService(_db);
    }

    public async Task DisposeAsync()
    {
        if (_db != null) await _db.DisposeAsync();
        _redisConn?.Dispose();
        if (_postgres != null) await _postgres.DisposeAsync();
        if (_redis != null) await _redis.DisposeAsync();
    }

    /// <summary>
    /// Requirement 13.1, 13.2: Register a new user with valid data — should succeed.
    /// </summary>
    [Fact]
    public async Task Register_WithValidData_Succeeds()
    {
        var request = new RegisterRequest(
            Username: "newuser",
            Email: "newuser@example.com",
            Password: "SecurePass1!",
            ConfirmPassword: "SecurePass1!",
            GivenName: "New",
            FamilyName: "User"
        );

        var result = await _registrationService!.RegisterAsync(request);

        Assert.True(result.Success);
        Assert.NotNull(result.UserId);
        Assert.Null(result.Error);
    }

    /// <summary>
    /// Requirement 13.4: After registration, user has "user" role and password is BCrypt-hashed.
    /// </summary>
    [Fact]
    public async Task Register_AssignsUserRole_AndHashesPassword()
    {
        var request = new RegisterRequest(
            Username: "roletest",
            Email: "roletest@example.com",
            Password: "SecurePass1!",
            ConfirmPassword: "SecurePass1!",
            GivenName: "Role",
            FamilyName: "Test"
        );

        var result = await _registrationService!.RegisterAsync(request);

        Assert.True(result.Success);
        Assert.NotNull(result.UserId);

        var profile = await _userService!.GetProfileAsync(result.UserId!.Value);
        Assert.NotNull(profile);
        Assert.Contains("user", profile!.Roles);

        // Verify password is hashed (not stored in plain text)
        var userEntity = await _db!.Users.FindAsync(result.UserId!.Value);
        Assert.NotNull(userEntity);
        Assert.NotEqual("SecurePass1!", userEntity!.PasswordHash);
        Assert.True(BCrypt.Net.BCrypt.Verify("SecurePass1!", userEntity.PasswordHash));
    }

    /// <summary>
    /// Requirement 13.2: Duplicate username should fail with "username_taken".
    /// </summary>
    [Fact]
    public async Task Register_DuplicateUsername_Fails()
    {
        var request = new RegisterRequest(
            Username: TestCredentials.AdminUsername, // already seeded
            Email: "unique@example.com",
            Password: "SecurePass1!",
            ConfirmPassword: "SecurePass1!",
            GivenName: "[given]",
            FamilyName: "[family]"
        );

        var result = await _registrationService!.RegisterAsync(request);

        Assert.False(result.Success);
        Assert.Equal("username_taken", result.Error);
    }

    /// <summary>
    /// Requirement 13.2: Duplicate email should fail with "email_taken".
    /// </summary>
    [Fact]
    public async Task Register_DuplicateEmail_Fails()
    {
        var request = new RegisterRequest(
            Username: "uniqueuser",
            Email: TestCredentials.AdminEmail, // already seeded
            Password: "SecurePass1!",
            ConfirmPassword: "SecurePass1!",
            GivenName: "[given]",
            FamilyName: "[family]"
        );

        var result = await _registrationService!.RegisterAsync(request);

        Assert.False(result.Success);
        Assert.Equal("email_taken", result.Error);
    }

    /// <summary>
    /// Full flow: register → login → create session → get profile.
    /// Validates Requirements 13.1, 13.4, 11.1
    /// </summary>
    [Fact]
    public async Task FullFlow_Register_Login_Session_Profile()
    {
        // 1. Register
        var request = new RegisterRequest(
            Username: "flowuser",
            Email: "flowuser@example.com",
            Password: "FlowPass99!",
            ConfirmPassword: "FlowPass99!",
            GivenName: "Flow",
            FamilyName: "User"
        );

        var regResult = await _registrationService!.RegisterAsync(request);
        Assert.True(regResult.Success);
        Assert.NotNull(regResult.UserId);

        // 2. Validate credentials (login)
        var credResult = await _credentialValidator!.ValidateAsync("flowuser", "FlowPass99!");
        Assert.True(credResult.IsValid);
        Assert.Equal(regResult.UserId!.Value.ToString(), credResult.UserId);

        // 3. Create session
        var session = await _sessionService!.CreateSessionAsync(
            userId: credResult.UserId!,
            clientId: "test-client",
            scopes: new[] { "openid", "profile" }
        );

        Assert.NotNull(session);
        Assert.Equal(credResult.UserId, session.UserId);
        Assert.True(session.ExpiresAt > DateTimeOffset.UtcNow);

        // 4. Retrieve active session
        var activeSession = await _sessionService.GetActiveSessionAsync(session.SessionId);
        Assert.NotNull(activeSession);
        Assert.Equal(session.SessionId, activeSession!.SessionId);

        // 5. Get profile
        var profile = await _userService!.GetProfileAsync(regResult.UserId!.Value);
        Assert.NotNull(profile);
        Assert.Equal("flowuser", profile!.Username);
        Assert.Equal("flowuser@example.com", profile.Email);
        Assert.Equal("Flow", profile.GivenName);
        Assert.Equal("User", profile.FamilyName);
        Assert.Contains("user", profile.Roles);
    }
}
