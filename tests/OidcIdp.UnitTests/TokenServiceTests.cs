using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.Tokens;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Crypto;
using OidcIdp.Infrastructure.Services;
using OidcIdp.UnitTests.Helpers;

namespace OidcIdp.UnitTests;

public class TokenServiceTests
{
    private static (TokenService service, RsaKeyProvider keyProvider) CreateTokenService()
    {
        var keyProvider = new RsaKeyProvider();
        var fakeRedis = RedisTestHelper.CreateFakeMultiplexer();
        var service = new TokenService(keyProvider, fakeRedis, "https://test.example.com");
        return (service, keyProvider);
    }

    [Fact]
    public async Task IssueTokenSet_ReturnsValidTokens()
    {
        var (service, _) = CreateTokenService();
        var context = new TokenIssuanceContext("user-1", "client-1", new[] { "openid" });

        var tokenSet = await service.IssueTokenSetAsync(context);

        Assert.NotNull(tokenSet.AccessToken);
        Assert.NotNull(tokenSet.IdToken);
        Assert.Equal(3600, tokenSet.ExpiresIn);
    }

    [Fact]
    public async Task IssueTokenSet_WithOfflineAccess_ReturnsRefreshToken()
    {
        var (service, _) = CreateTokenService();
        var context = new TokenIssuanceContext("user-1", "client-1", new[] { "openid", "offline_access" });

        var tokenSet = await service.IssueTokenSetAsync(context);

        Assert.NotNull(tokenSet.RefreshToken);
    }

    [Fact]
    public async Task IssueTokenSet_WithoutOfflineAccess_NoRefreshToken()
    {
        var (service, _) = CreateTokenService();
        var context = new TokenIssuanceContext("user-1", "client-1", new[] { "openid" });

        var tokenSet = await service.IssueTokenSetAsync(context);

        Assert.Null(tokenSet.RefreshToken);
    }

    [Fact]
    public async Task ValidateAccessToken_ValidToken_ReturnsPrincipal()
    {
        var (service, _) = CreateTokenService();
        var context = new TokenIssuanceContext("user-1", "client-1", new[] { "openid" });

        var tokenSet = await service.IssueTokenSetAsync(context);
        var principal = await service.ValidateAccessTokenAsync(tokenSet.AccessToken);

        Assert.NotNull(principal);
        Assert.Equal("user-1", principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value);
    }

    [Fact]
    public async Task ValidateAccessToken_ExpiredToken_ThrowsException()
    {
        var (service, keyProvider) = CreateTokenService();

        // Create an expired token manually - set NotBefore in the past too
        var handler = new JwtSecurityTokenHandler();
        var past = DateTime.UtcNow.AddSeconds(-10);
        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new System.Security.Claims.ClaimsIdentity(new[]
            {
                new System.Security.Claims.Claim(JwtRegisteredClaimNames.Sub, "user-1"),
                new System.Security.Claims.Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
            }),
            NotBefore = past,
            Expires = past.AddSeconds(1), // expired 9 seconds ago
            IssuedAt = past,
            Issuer = "https://test.example.com",
            Audience = "client-1",
            SigningCredentials = keyProvider.GetSigningCredentials()
        };
        var expiredToken = handler.WriteToken(handler.CreateToken(tokenDescriptor));

        await Assert.ThrowsAnyAsync<Exception>(() => service.ValidateAccessTokenAsync(expiredToken));
    }

    [Fact]
    public async Task ValidateAccessToken_RevokedToken_ThrowsException()
    {
        var (service, _) = CreateTokenService();
        var context = new TokenIssuanceContext("user-1", "client-1", new[] { "openid" });

        var tokenSet = await service.IssueTokenSetAsync(context);
        await service.RevokeTokenAsync(tokenSet.AccessToken, "access_token", "client-1");

        await Assert.ThrowsAnyAsync<Exception>(() => service.ValidateAccessTokenAsync(tokenSet.AccessToken));
    }

    [Fact]
    public async Task RefreshTokens_ValidRefreshToken_ReturnsNewTokenSet()
    {
        var (service, _) = CreateTokenService();
        var context = new TokenIssuanceContext("user-1", "client-1", new[] { "openid", "offline_access" });

        var tokenSet1 = await service.IssueTokenSetAsync(context);
        Assert.NotNull(tokenSet1.RefreshToken);

        var tokenSet2 = await service.RefreshTokensAsync(tokenSet1.RefreshToken!, "client-1");

        Assert.NotNull(tokenSet2.AccessToken);
        Assert.NotEqual(tokenSet1.AccessToken, tokenSet2.AccessToken);
        Assert.NotEqual(tokenSet1.RefreshToken, tokenSet2.RefreshToken);
    }

    [Fact]
    public async Task RefreshTokens_UsedRefreshToken_ThrowsException()
    {
        var (service, _) = CreateTokenService();
        var context = new TokenIssuanceContext("user-1", "client-1", new[] { "openid", "offline_access" });

        var tokenSet = await service.IssueTokenSetAsync(context);
        await service.RefreshTokensAsync(tokenSet.RefreshToken!, "client-1");

        // Second use should fail
        await Assert.ThrowsAnyAsync<Exception>(() =>
            service.RefreshTokensAsync(tokenSet.RefreshToken!, "client-1"));
    }

    [Fact]
    public async Task RevokeToken_IsIdempotent()
    {
        var (service, _) = CreateTokenService();
        var context = new TokenIssuanceContext("user-1", "client-1", new[] { "openid", "offline_access" });

        var tokenSet = await service.IssueTokenSetAsync(context);

        // Revoke twice - should not throw
        await service.RevokeTokenAsync(tokenSet.RefreshToken!, "refresh_token", "client-1");
        await service.RevokeTokenAsync(tokenSet.RefreshToken!, "refresh_token", "client-1");
    }

    [Fact]
    public async Task RevokeRefreshToken_CascadesRevokeToAccessToken()
    {
        var (service, _) = CreateTokenService();
        var context = new TokenIssuanceContext("user-1", "client-1", new[] { "openid", "offline_access" });

        var tokenSet = await service.IssueTokenSetAsync(context);

        var handler = new JwtSecurityTokenHandler();
        var jwt = handler.ReadJwtToken(tokenSet.AccessToken);
        var jti = jwt.Claims.First(c => c.Type == JwtRegisteredClaimNames.Jti).Value;

        await service.RevokeTokenAsync(tokenSet.RefreshToken!, "refresh_token", "client-1");

        var isRevoked = await service.IsTokenRevokedAsync(jti);
        Assert.True(isRevoked);
    }
}
