using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OidcIdp.Infrastructure.Data;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace OidcIdp.IntegrationTests;

/// <summary>
/// Integration tests for the User Consent Screen flow.
/// Requires Docker to be running (Testcontainers spins up PostgreSQL + Redis).
/// </summary>
public class ConsentFlowIntegrationTests : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private RedisContainer? _redis;
    private WebApplicationFactory<Program>? _factory;

    // Redirect URIs matching seed data
    private const string ConfidentialRedirectUri = "https://app.example.com/callback";
    private const string PublicRedirectUri = "http://localhost:3000/callback";

    public async Task InitializeAsync()
    {
        _postgres = TestcontainersConfiguration.CreatePostgresBuilder().Build();
        _redis = TestcontainersConfiguration.CreateRedisBuilder().Build();

        await _postgres.StartAsync();
        await _redis.StartAsync();

        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    // Replace DbContext with test container
                    var dbDescriptor = services.SingleOrDefault(d =>
                        d.ServiceType == typeof(DbContextOptions<OidcDbContext>));
                    if (dbDescriptor != null) services.Remove(dbDescriptor);

                    services.AddDbContext<OidcDbContext>(options =>
                        options.UseNpgsql(_postgres!.GetConnectionString()));

                    // Replace Redis with test container
                    var redisDescriptor = services.SingleOrDefault(d =>
                        d.ServiceType == typeof(StackExchange.Redis.IConnectionMultiplexer));
                    if (redisDescriptor != null) services.Remove(redisDescriptor);

                    services.AddSingleton<StackExchange.Redis.IConnectionMultiplexer>(_ =>
                        StackExchange.Redis.ConnectionMultiplexer.Connect(_redis!.GetConnectionString()));

                    // Override Redis cache (used by session middleware) to point to test container
                    var redisCacheDescriptor = services.SingleOrDefault(d =>
                        d.ServiceType == typeof(Microsoft.Extensions.Caching.StackExchangeRedis.RedisCache));
                    if (redisCacheDescriptor != null) services.Remove(redisCacheDescriptor);

                    services.AddStackExchangeRedisCache(options =>
                    {
                        options.Configuration = _redis!.GetConnectionString();
                        options.InstanceName = "oidc_session:";
                    });
                });

                builder.UseSetting("Jwt:Issuer", "https://localhost");
            });

        // Run migrations and seed test data
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OidcDbContext>();
        await db.Database.MigrateAsync();
        await DatabaseSeeder.SeedAsync(db);
    }

    public async Task DisposeAsync()
    {
        if (_factory != null) await _factory.DisposeAsync();
        if (_postgres != null) await _postgres.DisposeAsync();
        if (_redis != null) await _redis.DisposeAsync();
    }

    /// <summary>
    /// Creates an HttpClient with cookie support and no auto-redirect.
    /// The CookieContainer is required for session cookies (oidc_session, oidc_consent_session).
    /// </summary>
    private HttpClient CreateClient()
    {
        // Use the test server's handler wrapped in an HttpClientHandler-compatible way.
        // WebApplicationFactory.Server.CreateHandler() returns the in-process handler.
        var cookieContainer = new System.Net.CookieContainer();
        var innerHandler = _factory!.Server.CreateHandler();
        var handler = new CookieCapturingHandler(cookieContainer, innerHandler);
        var httpClient = new HttpClient(handler)
        {
            BaseAddress = _factory.Server.BaseAddress
        };
        return httpClient;
    }

    /// <summary>
    /// A delegating handler that manages cookies via a CookieContainer and suppresses auto-redirects.
    /// </summary>
    private sealed class CookieCapturingHandler : DelegatingHandler
    {
        private readonly System.Net.CookieContainer _cookieContainer;

        public CookieCapturingHandler(System.Net.CookieContainer cookieContainer, HttpMessageHandler innerHandler)
            : base(innerHandler)
        {
            _cookieContainer = cookieContainer;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            // Attach cookies from container to the request
            var cookieHeader = _cookieContainer.GetCookieHeader(request.RequestUri!);
            if (!string.IsNullOrEmpty(cookieHeader))
                request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);

            var response = await base.SendAsync(request, cancellationToken);

            // Capture Set-Cookie headers from the response
            if (response.Headers.TryGetValues("Set-Cookie", out var setCookieHeaders))
            {
                foreach (var setCookie in setCookieHeaders)
                    _cookieContainer.SetCookies(request.RequestUri!, setCookie);
            }

            return response;
        }
    }

    private static string ComputeCodeChallenge(string verifier)
    {
        var bytes = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static FormUrlEncodedContent BuildLoginForm(
        string username,
        string password,
        string clientId,
        string redirectUri,
        string scope = "openid profile email",
        string? state = null,
        string? codeChallenge = null,
        string? codeChallengeMethod = null)
    {
        var fields = new List<KeyValuePair<string, string>>
        {
            new("username", username),
            new("password", password),
            new("client_id", clientId),
            new("redirect_uri", redirectUri),
            new("scope", scope),
        };

        if (state != null) fields.Add(new("state", state));
        if (codeChallenge != null) fields.Add(new("code_challenge", codeChallenge));
        if (codeChallengeMethod != null) fields.Add(new("code_challenge_method", codeChallengeMethod));

        return new FormUrlEncodedContent(fields);
    }

    private static string ExtractQueryParam(string url, string param)
    {
        var uri = new Uri(url.StartsWith("http") ? url : "http://localhost" + url);
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query);
        return query.TryGetValue(param, out var value) ? value.FirstOrDefault() ?? string.Empty : string.Empty;
    }

    // ── Test 1 ───────────────────────────────────────────────────────────────

    /// <summary>
    /// POST to /Login with third-party client (require_consent=true) → response redirects to /Consent.
    /// Validates: Requirements 2.1, 2.2
    /// </summary>
    [Fact]
    public async Task ThirdPartyFlow_ConsentRequired_LoginRedirectsToConsent()
    {
        using var client = CreateClient();

        var loginForm = BuildLoginForm(
            username: TestCredentials.AdminUsername,
            password: TestCredentials.UserPassword,
            clientId: TestCredentials.PublicClientId,
            redirectUri: PublicRedirectUri,
            state: "state-123"
        );

        var response = await client.PostAsync("/Login", loginForm);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location?.ToString() ?? string.Empty;
        Assert.Contains("/Consent", location);
    }

    // ── Test 2 ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Full third-party flow: POST /Login → GET /Consent → POST /Consent?handler=Allow → get code → exchange for tokens.
    /// Validates: Requirements 2.1, 2.2, 4.1, 4.2, 4.3
    /// </summary>
    [Fact]
    public async Task ThirdPartyFlow_UserAllows_CompletesOidcFlow()
    {
        using var client = CreateClient();

        var codeVerifier = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var codeChallenge = ComputeCodeChallenge(codeVerifier);

        // Step 1: POST /Login → redirect to /Consent
        var loginForm = BuildLoginForm(
            username: TestCredentials.AdminUsername,
            password: TestCredentials.UserPassword,
            clientId: TestCredentials.PublicClientId,
            redirectUri: PublicRedirectUri,
            scope: "openid profile email",
            state: "state-allow-test",
            codeChallenge: codeChallenge,
            codeChallengeMethod: "S256"
        );

        var loginResponse = await client.PostAsync("/Login", loginForm);
        Assert.Equal(HttpStatusCode.Redirect, loginResponse.StatusCode);
        var consentLocation = loginResponse.Headers.Location?.ToString() ?? string.Empty;
        Assert.Contains("/Consent", consentLocation);

        // Step 2: GET /Consent → should return 200 (consent page)
        var consentGetResponse = await client.GetAsync("/Consent");
        Assert.Equal(HttpStatusCode.OK, consentGetResponse.StatusCode);

        // Step 3: POST /Consent?handler=Allow → redirect to redirect_uri with code
        var allowResponse = await client.PostAsync("/Consent?handler=Allow", new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.Redirect, allowResponse.StatusCode);

        var callbackLocation = allowResponse.Headers.Location?.ToString() ?? string.Empty;
        Assert.Contains(PublicRedirectUri, callbackLocation);
        Assert.Contains("code=", callbackLocation);
        Assert.Contains("state=state-allow-test", callbackLocation);

        // Step 4: Extract code and exchange for tokens
        var code = ExtractQueryParam(callbackLocation, "code");
        Assert.NotEmpty(code);

        var tokenForm = new FormUrlEncodedContent(new[]
        {
            new KeyValuePair<string, string>("grant_type", "authorization_code"),
            new KeyValuePair<string, string>("code", code),
            new KeyValuePair<string, string>("code_verifier", codeVerifier),
            new KeyValuePair<string, string>("redirect_uri", PublicRedirectUri),
            new KeyValuePair<string, string>("client_id", TestCredentials.PublicClientId)
        });

        var tokenResponse = await client.PostAsync("/oauth2/token", tokenForm);
        Assert.Equal(HttpStatusCode.OK, tokenResponse.StatusCode);

        var tokenData = await tokenResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEmpty(tokenData.GetProperty("access_token").GetString() ?? string.Empty);
        Assert.NotEmpty(tokenData.GetProperty("id_token").GetString() ?? string.Empty);
    }

    // ── Test 3 ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Third-party flow deny: POST /Login → GET /Consent → POST /Consent?handler=Deny → redirect with error=access_denied.
    /// Validates: Requirements 5.1, 5.2, 5.3, 5.4
    /// </summary>
    [Fact]
    public async Task ThirdPartyFlow_UserDenies_ReturnsAccessDenied()
    {
        using var client = CreateClient();

        // Step 1: POST /Login → redirect to /Consent
        var loginForm = BuildLoginForm(
            username: TestCredentials.RegularUsername,
            password: TestCredentials.UserPassword,
            clientId: TestCredentials.PublicClientId,
            redirectUri: PublicRedirectUri,
            state: "state-deny-test"
        );

        var loginResponse = await client.PostAsync("/Login", loginForm);
        Assert.Equal(HttpStatusCode.Redirect, loginResponse.StatusCode);
        Assert.Contains("/Consent", loginResponse.Headers.Location?.ToString() ?? string.Empty);

        // Step 2: GET /Consent
        var consentGetResponse = await client.GetAsync("/Consent");
        Assert.Equal(HttpStatusCode.OK, consentGetResponse.StatusCode);

        // Step 3: POST /Consent?handler=Deny → redirect with error=access_denied
        var denyResponse = await client.PostAsync("/Consent?handler=Deny", new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.Redirect, denyResponse.StatusCode);

        var denyLocation = denyResponse.Headers.Location?.ToString() ?? string.Empty;
        Assert.Contains(PublicRedirectUri, denyLocation);
        Assert.Contains("error=access_denied", denyLocation);
        Assert.Contains("state=state-deny-test", denyLocation);

        // Ensure no code was issued
        Assert.DoesNotContain("code=", denyLocation);
    }

    // ── Test 4 ───────────────────────────────────────────────────────────────

    /// <summary>
    /// First-party flow: POST /Login with first-party client (require_consent=false) → get code directly, no /Consent redirect.
    /// Validates: Requirements 2.3
    /// </summary>
    [Fact]
    public async Task FirstPartyFlow_SkipsConsent_CompletesOidcFlow()
    {
        using var client = CreateClient();

        var codeVerifier = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var codeChallenge = ComputeCodeChallenge(codeVerifier);

        // POST /Login with confidential (first-party) client → should redirect directly to callback with code
        var loginForm = BuildLoginForm(
            username: TestCredentials.AdminUsername,
            password: TestCredentials.UserPassword,
            clientId: TestCredentials.ConfidentialClientId,
            redirectUri: ConfidentialRedirectUri,
            scope: "openid profile email",
            state: "state-firstparty",
            codeChallenge: codeChallenge,
            codeChallengeMethod: "S256"
        );

        var loginResponse = await client.PostAsync("/Login", loginForm);

        Assert.Equal(HttpStatusCode.Redirect, loginResponse.StatusCode);
        var location = loginResponse.Headers.Location?.ToString() ?? string.Empty;

        // Must redirect to callback with code — NOT to /Consent
        Assert.DoesNotContain("/Consent", location);
        Assert.Contains(ConfidentialRedirectUri, location);
        Assert.Contains("code=", location);
        Assert.Contains("state=state-firstparty", location);

        // Exchange code for tokens to verify the full flow works
        var code = ExtractQueryParam(location, "code");
        Assert.NotEmpty(code);

        var tokenForm = new FormUrlEncodedContent(new[]
        {
            new KeyValuePair<string, string>("grant_type", "authorization_code"),
            new KeyValuePair<string, string>("code", code),
            new KeyValuePair<string, string>("code_verifier", codeVerifier),
            new KeyValuePair<string, string>("redirect_uri", ConfidentialRedirectUri),
            new KeyValuePair<string, string>("client_id", TestCredentials.ConfidentialClientId)
        });

        var tokenResponse = await client.PostAsync("/oauth2/token", tokenForm);
        Assert.Equal(HttpStatusCode.OK, tokenResponse.StatusCode);
    }

    // ── Test 5 ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Consent persistence: first login + allow → second login → no /Consent redirect (code issued directly).
    /// Validates: Requirements 2.4, 6.4
    /// </summary>
    [Fact]
    public async Task ConsentPersistence_SecondLogin_SkipsConsent()
    {
        // Use a fresh client for the first login (first user session)
        using var firstClient = CreateClient();

        var codeVerifier1 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var codeChallenge1 = ComputeCodeChallenge(codeVerifier1);

        // First login → redirects to /Consent
        var loginForm1 = BuildLoginForm(
            username: TestCredentials.RegularUsername,
            password: TestCredentials.UserPassword,
            clientId: TestCredentials.PublicClientId,
            redirectUri: PublicRedirectUri,
            scope: "openid profile email",
            state: "state-persist-1",
            codeChallenge: codeChallenge1,
            codeChallengeMethod: "S256"
        );

        var loginResponse1 = await firstClient.PostAsync("/Login", loginForm1);
        Assert.Equal(HttpStatusCode.Redirect, loginResponse1.StatusCode);
        Assert.Contains("/Consent", loginResponse1.Headers.Location?.ToString() ?? string.Empty);

        // GET /Consent
        await firstClient.GetAsync("/Consent");

        // Allow consent
        var allowResponse = await firstClient.PostAsync("/Consent?handler=Allow", new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.Redirect, allowResponse.StatusCode);
        Assert.Contains("code=", allowResponse.Headers.Location?.ToString() ?? string.Empty);

        // Second login with a fresh client (new browser session, but same user credentials)
        // The consent record is persisted in DB, so the second login should skip consent
        using var secondClient = CreateClient();

        var codeVerifier2 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var codeChallenge2 = ComputeCodeChallenge(codeVerifier2);

        var loginForm2 = BuildLoginForm(
            username: TestCredentials.RegularUsername,
            password: TestCredentials.UserPassword,
            clientId: TestCredentials.PublicClientId,
            redirectUri: PublicRedirectUri,
            scope: "openid profile email",
            state: "state-persist-2",
            codeChallenge: codeChallenge2,
            codeChallengeMethod: "S256"
        );

        var loginResponse2 = await secondClient.PostAsync("/Login", loginForm2);

        Assert.Equal(HttpStatusCode.Redirect, loginResponse2.StatusCode);
        var location2 = loginResponse2.Headers.Location?.ToString() ?? string.Empty;

        // Second login must NOT redirect to /Consent — code issued directly
        Assert.DoesNotContain("/Consent", location2);
        Assert.Contains(PublicRedirectUri, location2);
        Assert.Contains("code=", location2);
    }
}
