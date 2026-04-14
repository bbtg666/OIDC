using Microsoft.EntityFrameworkCore;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Crypto;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Services;
using OidcIdp.UnitTests.Helpers;
using System.Security.Cryptography;
using System.Text;

namespace OidcIdp.UnitTests;

public class AuthorizationServiceTests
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

    [Fact]
    public async Task ValidateRequest_ValidRequest_ReturnsSuccess()
    {
        var (authService, clientRegistry) = CreateServices(nameof(ValidateRequest_ValidRequest_ReturnsSuccess));

        var client = await clientRegistry.RegisterClientAsync(new ClientRegistrationRequest(
            ClientName: "Test", RedirectUris: new[] { "https://app.example.com/callback" }));

        var request = new AuthorizationRequest(
            ResponseType: "code",
            ClientId: client.ClientId,
            RedirectUri: "https://app.example.com/callback",
            Scope: "openid",
            State: "state123",
            Nonce: null,
            CodeChallenge: null,
            CodeChallengeMethod: null
        );

        var result = await authService.ValidateAuthorizationRequestAsync(request);
        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task ValidateRequest_InvalidRedirectUri_ReturnsError()
    {
        var (authService, clientRegistry) = CreateServices(nameof(ValidateRequest_InvalidRedirectUri_ReturnsError));

        var client = await clientRegistry.RegisterClientAsync(new ClientRegistrationRequest(
            ClientName: "Test", RedirectUris: new[] { "https://app.example.com/callback" }));

        var request = new AuthorizationRequest(
            ResponseType: "code",
            ClientId: client.ClientId,
            RedirectUri: "https://evil.example.com/callback",
            Scope: "openid",
            State: null,
            Nonce: null,
            CodeChallenge: null,
            CodeChallengeMethod: null
        );

        var result = await authService.ValidateAuthorizationRequestAsync(request);
        Assert.False(result.IsValid);
        Assert.Equal("invalid_request", result.Error);
    }

    [Fact]
    public async Task ExchangeCode_ValidRequest_ReturnsTokens()
    {
        var (authService, clientRegistry) = CreateServices(nameof(ExchangeCode_ValidRequest_ReturnsTokens));

        var client = await clientRegistry.RegisterClientAsync(new ClientRegistrationRequest(
            ClientName: "Test", RedirectUris: new[] { "https://app.example.com/callback" }));

        var authRequest = new AuthorizationRequest(
            ResponseType: "code",
            ClientId: client.ClientId,
            RedirectUri: "https://app.example.com/callback",
            Scope: "openid",
            State: null,
            Nonce: null,
            CodeChallenge: null,
            CodeChallengeMethod: null
        );

        var code = await authService.IssueAuthorizationCodeAsync("user-1", authRequest);

        var tokenRequest = new TokenRequest(
            GrantType: "authorization_code",
            Code: code,
            RedirectUri: "https://app.example.com/callback",
            ClientId: client.ClientId
        );

        var result = await authService.ExchangeCodeForTokensAsync(tokenRequest);

        Assert.Null(result.Error);
        Assert.NotNull(result.TokenSet);
        Assert.NotNull(result.TokenSet!.AccessToken);
    }

    [Fact]
    public async Task ExchangeCode_PkceMismatch_ReturnsInvalidGrant()
    {
        var (authService, clientRegistry) = CreateServices(nameof(ExchangeCode_PkceMismatch_ReturnsInvalidGrant));

        var client = await clientRegistry.RegisterClientAsync(new ClientRegistrationRequest(
            ClientName: "Test", RedirectUris: new[] { "https://app.example.com/callback" }));

        var verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
        var challenge = ComputeCodeChallenge(verifier);

        var authRequest = new AuthorizationRequest(
            ResponseType: "code",
            ClientId: client.ClientId,
            RedirectUri: "https://app.example.com/callback",
            Scope: "openid",
            State: null,
            Nonce: null,
            CodeChallenge: challenge,
            CodeChallengeMethod: "S256"
        );

        var code = await authService.IssueAuthorizationCodeAsync("user-1", authRequest);

        var tokenRequest = new TokenRequest(
            GrantType: "authorization_code",
            Code: code,
            CodeVerifier: "wrong-verifier",
            RedirectUri: "https://app.example.com/callback",
            ClientId: client.ClientId
        );

        var result = await authService.ExchangeCodeForTokensAsync(tokenRequest);
        Assert.Equal("invalid_grant", result.Error);
    }

    [Fact]
    public async Task ExchangeCode_CodeReuse_ReturnsInvalidGrant()
    {
        var (authService, clientRegistry) = CreateServices(nameof(ExchangeCode_CodeReuse_ReturnsInvalidGrant));

        var client = await clientRegistry.RegisterClientAsync(new ClientRegistrationRequest(
            ClientName: "Test", RedirectUris: new[] { "https://app.example.com/callback" }));

        var authRequest = new AuthorizationRequest(
            ResponseType: "code",
            ClientId: client.ClientId,
            RedirectUri: "https://app.example.com/callback",
            Scope: "openid",
            State: null,
            Nonce: null,
            CodeChallenge: null,
            CodeChallengeMethod: null
        );

        var code = await authService.IssueAuthorizationCodeAsync("user-1", authRequest);
        var tokenRequest = new TokenRequest(
            GrantType: "authorization_code",
            Code: code,
            RedirectUri: "https://app.example.com/callback",
            ClientId: client.ClientId
        );

        await authService.ExchangeCodeForTokensAsync(tokenRequest); // first use
        var result = await authService.ExchangeCodeForTokensAsync(tokenRequest); // second use

        Assert.Equal("invalid_grant", result.Error);
    }

    [Fact]
    public async Task ExchangeCode_ExpiredCode_ReturnsInvalidGrant()
    {
        var (authService, clientRegistry) = CreateServices(nameof(ExchangeCode_ExpiredCode_ReturnsInvalidGrant));

        var client = await clientRegistry.RegisterClientAsync(new ClientRegistrationRequest(
            ClientName: "Test", RedirectUris: new[] { "https://app.example.com/callback" }));

        // Use a non-existent code (simulates expired)
        var tokenRequest = new TokenRequest(
            GrantType: "authorization_code",
            Code: "expired-or-nonexistent-code",
            RedirectUri: "https://app.example.com/callback",
            ClientId: client.ClientId
        );

        var result = await authService.ExchangeCodeForTokensAsync(tokenRequest);
        Assert.Equal("invalid_grant", result.Error);
    }
}
