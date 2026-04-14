using System.IdentityModel.Tokens.Jwt;
using FsCheck;
using FsCheck.Xunit;
using Microsoft.IdentityModel.Tokens;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Crypto;
using OidcIdp.Infrastructure.Services;
using OidcIdp.UnitTests.Helpers;

namespace OidcIdp.UnitTests.Properties;

// Feature: oidc-identity-provider
public class TokenPropertyTests
{
    private static (TokenService service, RsaKeyProvider keyProvider) CreateTokenService()
    {
        var keyProvider = new RsaKeyProvider(); // ephemeral key
        var fakeRedis = RedisTestHelper.CreateFakeMultiplexer();
        var service = new TokenService(keyProvider, fakeRedis, "https://test.example.com");
        return (service, keyProvider);
    }

    // Property 12: ID Token Format and Required Claims
    // Feature: oidc-identity-provider, Property 12: ID Token Format and Required Claims
    // Validates: Requirements 4.1, 4.2
    [Property(MaxTest = 100)]
    public bool IdToken_HasRequiredClaims_AndRS256Algorithm(NonEmptyString userId, NonEmptyString clientId)
    {
        var (service, _) = CreateTokenService();
        var context = new TokenIssuanceContext(userId.Get, clientId.Get, new[] { "openid" });

        var tokenSet = service.IssueTokenSetAsync(context).GetAwaiter().GetResult();

        var handler = new JwtSecurityTokenHandler();
        var jwt = handler.ReadJwtToken(tokenSet.IdToken);

        return jwt.Header.Alg == SecurityAlgorithms.RsaSha256
            && jwt.Claims.Any(c => c.Type == JwtRegisteredClaimNames.Sub)
            && jwt.Claims.Any(c => c.Type == JwtRegisteredClaimNames.Iss)
            && jwt.Claims.Any(c => c.Type == JwtRegisteredClaimNames.Aud)
            && jwt.Claims.Any(c => c.Type == JwtRegisteredClaimNames.Exp)
            && jwt.Claims.Any(c => c.Type == JwtRegisteredClaimNames.Iat);
    }

    // Property 13: Access Token TTL
    // Feature: oidc-identity-provider, Property 13: Access Token TTL
    // Validates: Requirements 4.3
    [Property(MaxTest = 100)]
    public bool AccessToken_HasExactly3600SecondTtl(NonEmptyString userId, NonEmptyString clientId)
    {
        var (service, _) = CreateTokenService();
        var context = new TokenIssuanceContext(userId.Get, clientId.Get, new[] { "openid" });

        var tokenSet = service.IssueTokenSetAsync(context).GetAwaiter().GetResult();

        var handler = new JwtSecurityTokenHandler();
        var jwt = handler.ReadJwtToken(tokenSet.AccessToken);

        var ttl = jwt.ValidTo - jwt.IssuedAt;
        return Math.Abs(ttl.TotalSeconds - 3600) < 2; // allow 2 second tolerance
    }

    // Property 14: Token Round-Trip JWKS Verification
    // Feature: oidc-identity-provider, Property 14: Token Round-Trip JWKS Verification
    // Validates: Requirements 4.7, 4.1, 4.2
    [Property(MaxTest = 100)]
    public bool IdToken_CanBeVerified_WithJwks(NonEmptyString userId, NonEmptyString clientId)
    {
        var (service, keyProvider) = CreateTokenService();
        var context = new TokenIssuanceContext(userId.Get, clientId.Get, new[] { "openid" });

        var tokenSet = service.IssueTokenSetAsync(context).GetAwaiter().GetResult();

        // Verify using JWKS public key
        var jwks = keyProvider.GetJsonWebKeySet();
        var handler = new JwtSecurityTokenHandler();
        handler.InboundClaimTypeMap.Clear();
        var validationParams = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = "https://test.example.com",
            ValidateAudience = false,
            ValidateLifetime = true,
            IssuerSigningKeys = jwks.Keys,
            ClockSkew = TimeSpan.Zero
        };

        try
        {
            var principal = handler.ValidateToken(tokenSet.IdToken, validationParams, out _);
            return principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value == userId.Get;
        }
        catch
        {
            return false;
        }
    }

    // Property 15: Refresh Token Rotation
    // Feature: oidc-identity-provider, Property 15: Refresh Token Rotation
    // Validates: Requirements 4.4
    [Property(MaxTest = 50)]
    public bool RefreshToken_Rotation_ProducesNewTokens(NonEmptyString userId, NonEmptyString clientId)
    {
        var (service, _) = CreateTokenService();
        var context = new TokenIssuanceContext(userId.Get, clientId.Get, new[] { "openid", "offline_access" });

        var tokenSet1 = service.IssueTokenSetAsync(context).GetAwaiter().GetResult();
        if (tokenSet1.RefreshToken == null) return false;

        var tokenSet2 = service.RefreshTokensAsync(tokenSet1.RefreshToken, clientId.Get)
            .GetAwaiter().GetResult();

        return tokenSet2.AccessToken != tokenSet1.AccessToken
            && tokenSet2.RefreshToken != tokenSet1.RefreshToken;
    }

    // Property 18: Token Revocation Cascade
    // Feature: oidc-identity-provider, Property 18: Token Revocation Cascade
    // Validates: Requirements 6.1, 6.2
    [Property(MaxTest = 50)]
    public bool RevokedRefreshToken_CascadesTo_AccessToken(NonEmptyString userId, NonEmptyString clientId)
    {
        var (service, _) = CreateTokenService();
        var context = new TokenIssuanceContext(userId.Get, clientId.Get, new[] { "openid", "offline_access" });

        var tokenSet = service.IssueTokenSetAsync(context).GetAwaiter().GetResult();
        if (tokenSet.RefreshToken == null) return false;

        // Extract access token JTI
        var handler = new JwtSecurityTokenHandler();
        var jwt = handler.ReadJwtToken(tokenSet.AccessToken);
        var jti = jwt.Claims.First(c => c.Type == JwtRegisteredClaimNames.Jti).Value;

        // Revoke refresh token
        service.RevokeTokenAsync(tokenSet.RefreshToken, "refresh_token", clientId.Get)
            .GetAwaiter().GetResult();

        // Access token should now be revoked
        return service.IsTokenRevokedAsync(jti).GetAwaiter().GetResult();
    }
}
