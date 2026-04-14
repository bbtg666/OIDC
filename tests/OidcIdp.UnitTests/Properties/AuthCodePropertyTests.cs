using FsCheck;
using FsCheck.Xunit;
using Microsoft.EntityFrameworkCore;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Crypto;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Services;
using OidcIdp.UnitTests.Helpers;
using System.Security.Cryptography;
using System.Text;

namespace OidcIdp.UnitTests.Properties;

// Feature: oidc-identity-provider
public class AuthCodePropertyTests
{
    private static OidcDbContext CreateInMemoryDb(string dbName)
    {
        var options = new DbContextOptionsBuilder<OidcDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new OidcDbContext(options);
    }

    private static (AuthorizationService authService, ClientRegistry clientRegistry) CreateServices(string dbName)
    {
        var db = CreateInMemoryDb(dbName);
        var redis = RedisTestHelper.CreateFakeMultiplexer();
        var clientRegistry = new ClientRegistry(db);
        var keyProvider = new RsaKeyProvider();
        var tokenService = new TokenService(keyProvider, redis, "https://test.example.com");
        var authService = new AuthorizationService(clientRegistry, tokenService, redis);
        return (authService, clientRegistry);
    }

    private static string ComputeCodeChallenge(string verifier)
    {
        var bytes = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    // Property 9: Authorization Code One-Time Use and Reuse Detection
    // Feature: oidc-identity-provider, Property 9: Authorization Code One-Time Use and Reuse Detection
    // Validates: Requirements 3.2, 3.4
    [Property(MaxTest = 50)]
    public bool AuthCode_IsOneTimeUse_ReuseReturnsError(NonEmptyString userId)
    {
        var dbName = $"AuthCodeOneTime_{Guid.NewGuid()}";
        var (authService, clientRegistry) = CreateServices(dbName);

        // Register a client
        var client = clientRegistry.RegisterClientAsync(new ClientRegistrationRequest(
            ClientName: "Test Client",
            RedirectUris: new[] { "https://app.example.com/callback" }
        )).GetAwaiter().GetResult();

        var request = new AuthorizationRequest(
            ResponseType: "code",
            ClientId: client.ClientId,
            RedirectUri: "https://app.example.com/callback",
            Scope: "openid",
            State: null,
            Nonce: null,
            CodeChallenge: null,
            CodeChallengeMethod: null
        );

        var code = authService.IssueAuthorizationCodeAsync(userId.Get, request)
            .GetAwaiter().GetResult();

        var tokenRequest = new TokenRequest(
            GrantType: "authorization_code",
            Code: code,
            RedirectUri: "https://app.example.com/callback",
            ClientId: client.ClientId
        );

        // First use - should succeed
        var result1 = authService.ExchangeCodeForTokensAsync(tokenRequest).GetAwaiter().GetResult();
        if (result1.Error != null) return false;

        // Second use - should fail
        var result2 = authService.ExchangeCodeForTokensAsync(tokenRequest).GetAwaiter().GetResult();
        return result2.Error == "invalid_grant";
    }

    // Property 10: PKCE Verification
    // Feature: oidc-identity-provider, Property 10: PKCE Verification
    // Validates: Requirements 3.5, 3.6
    [Property(MaxTest = 50)]
    public bool PKCE_WrongVerifier_ReturnsInvalidGrant(NonEmptyString userId)
    {
        var dbName = $"PkceVerification_{Guid.NewGuid()}";
        var (authService, clientRegistry) = CreateServices(dbName);

        var client = clientRegistry.RegisterClientAsync(new ClientRegistrationRequest(
            ClientName: "Test Client",
            RedirectUris: new[] { "https://app.example.com/callback" }
        )).GetAwaiter().GetResult();

        var verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"; // 43 chars
        var challenge = ComputeCodeChallenge(verifier);

        var request = new AuthorizationRequest(
            ResponseType: "code",
            ClientId: client.ClientId,
            RedirectUri: "https://app.example.com/callback",
            Scope: "openid",
            State: null,
            Nonce: null,
            CodeChallenge: challenge,
            CodeChallengeMethod: "S256"
        );

        var code = authService.IssueAuthorizationCodeAsync(userId.Get, request)
            .GetAwaiter().GetResult();

        // Use wrong verifier
        var tokenRequest = new TokenRequest(
            GrantType: "authorization_code",
            Code: code,
            CodeVerifier: "wrong-verifier-that-does-not-match-the-challenge",
            RedirectUri: "https://app.example.com/callback",
            ClientId: client.ClientId
        );

        var result = authService.ExchangeCodeForTokensAsync(tokenRequest).GetAwaiter().GetResult();
        return result.Error == "invalid_grant";
    }

    // Property 11: Redirect URI Binding
    // Feature: oidc-identity-provider, Property 11: Redirect URI Binding
    // Validates: Requirements 3.7
    [Property(MaxTest = 50)]
    public bool DifferentRedirectUri_InTokenRequest_ReturnsInvalidGrant(NonEmptyString userId)
    {
        var dbName = $"RedirectUriBinding_{Guid.NewGuid()}";
        var (authService, clientRegistry) = CreateServices(dbName);

        var client = clientRegistry.RegisterClientAsync(new ClientRegistrationRequest(
            ClientName: "Test Client",
            RedirectUris: new[] { "https://app.example.com/callback", "https://app.example.com/other" }
        )).GetAwaiter().GetResult();

        var request = new AuthorizationRequest(
            ResponseType: "code",
            ClientId: client.ClientId,
            RedirectUri: "https://app.example.com/callback",
            Scope: "openid",
            State: null,
            Nonce: null,
            CodeChallenge: null,
            CodeChallengeMethod: null
        );

        var code = authService.IssueAuthorizationCodeAsync(userId.Get, request)
            .GetAwaiter().GetResult();

        // Use different redirect_uri in token request
        var tokenRequest = new TokenRequest(
            GrantType: "authorization_code",
            Code: code,
            RedirectUri: "https://app.example.com/other", // different from auth request
            ClientId: client.ClientId
        );

        var result = authService.ExchangeCodeForTokensAsync(tokenRequest).GetAwaiter().GetResult();
        return result.Error == "invalid_grant";
    }
}
