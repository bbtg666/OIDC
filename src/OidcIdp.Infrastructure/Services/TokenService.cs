using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using OidcIdp.Infrastructure.Crypto;
using StackExchange.Redis;

namespace OidcIdp.Infrastructure.Services;

public class TokenService : ITokenService
{
    private readonly RsaKeyProvider _rsaKeyProvider;
    private readonly IDatabase _redis;
    private readonly string _issuer;
    private const int AccessTokenTtlSeconds = 3600;
    private const int RefreshTokenTtlSeconds = 2592000; // 30 days

    public TokenService(RsaKeyProvider rsaKeyProvider, IConnectionMultiplexer redis, string issuer)
    {
        _rsaKeyProvider = rsaKeyProvider;
        _redis = redis.GetDatabase();
        _issuer = issuer;
    }

    public async Task<TokenSet> IssueTokenSetAsync(
        TokenIssuanceContext context, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var accessTokenJti = Guid.NewGuid().ToString();
        var idTokenJti = Guid.NewGuid().ToString();

        // Issue Access Token (JWT RS256)
        var accessToken = IssueJwt(
            jti: accessTokenJti,
            subject: context.UserId,
            audience: context.ClientId,
            ttlSeconds: AccessTokenTtlSeconds,
            additionalClaims: new Dictionary<string, object>
            {
                ["scope"] = string.Join(" ", context.Scopes)
            }
        );

        // Issue ID Token (JWT RS256 with OIDC claims)
        var idTokenClaims = new Dictionary<string, object>
        {
            ["nonce"] = context.Nonce ?? string.Empty
        };

        var idToken = IssueJwt(
            jti: idTokenJti,
            subject: context.UserId,
            audience: context.ClientId,
            ttlSeconds: AccessTokenTtlSeconds,
            additionalClaims: idTokenClaims
        );

        // Issue Refresh Token (opaque, stored in Redis)
        string? refreshToken = null;
        if (context.Scopes.Contains("offline_access"))
        {
            refreshToken = await IssueRefreshTokenAsync(context.UserId, context.ClientId, context.Scopes, accessTokenJti);
        }

        return new TokenSet(
            AccessToken: accessToken,
            IdToken: idToken,
            RefreshToken: refreshToken,
            ExpiresIn: AccessTokenTtlSeconds
        );
    }

    public async Task<ClaimsPrincipal> ValidateAccessTokenAsync(
        string accessToken, CancellationToken ct = default)
    {
        var tokenHandler = new JwtSecurityTokenHandler();
        // Disable default claim type mapping so "sub" stays as "sub" (not ClaimTypes.NameIdentifier)
        tokenHandler.InboundClaimTypeMap.Clear();
        var validationParams = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = _issuer,
            ValidateAudience = false,
            ValidateLifetime = true,
            IssuerSigningKey = _rsaKeyProvider.GetPublicKey(),
            ClockSkew = TimeSpan.Zero
        };

        var principal = tokenHandler.ValidateToken(accessToken, validationParams, out var validatedToken);

        // Check revocation blacklist
        var jti = principal.FindFirst(JwtRegisteredClaimNames.Jti)?.Value;
        if (!string.IsNullOrEmpty(jti))
        {
            var isRevoked = await IsTokenRevokedAsync(jti, ct);
            if (isRevoked)
                throw new SecurityTokenException("Token has been revoked");
        }

        return principal;
    }

    public async Task<TokenSet> RefreshTokensAsync(
        string refreshToken, string clientId, CancellationToken ct = default)
    {
        var refreshKey = $"refresh:{refreshToken}";
        var refreshDataJson = await _redis.StringGetAsync(refreshKey);

        if (!refreshDataJson.HasValue)
            throw new SecurityTokenException("invalid_grant: Refresh token not found or expired");

        var refreshData = JsonSerializer.Deserialize<RefreshTokenData>(refreshDataJson!);
        if (refreshData == null || refreshData.ClientId != clientId)
            throw new SecurityTokenException("invalid_grant: Invalid refresh token");

        // Revoke old refresh token
        await _redis.KeyDeleteAsync(refreshKey);

        // Revoke old access token if tracked
        if (!string.IsNullOrEmpty(refreshData.AccessTokenJti))
        {
            var ttl = TimeSpan.FromSeconds(AccessTokenTtlSeconds);
            await _redis.StringSetAsync($"revoked:{refreshData.AccessTokenJti}", "1", ttl);
        }

        // Issue new token set
        var context = new TokenIssuanceContext(
            UserId: refreshData.UserId,
            ClientId: clientId,
            Scopes: refreshData.Scopes,
            RefreshTokenId: refreshToken
        );

        // Force offline_access to get new refresh token
        var scopesWithOffline = context.Scopes.Contains("offline_access")
            ? context.Scopes
            : context.Scopes.Append("offline_access").ToArray();

        return await IssueTokenSetAsync(context with { Scopes = scopesWithOffline }, ct);
    }

    public async Task RevokeTokenAsync(
        string token, string tokenTypeHint, string clientId, CancellationToken ct = default)
    {
        // Try as refresh token first
        var refreshKey = $"refresh:{token}";
        var refreshDataJson = await _redis.StringGetAsync(refreshKey);

        if (refreshDataJson.HasValue)
        {
            var refreshData = JsonSerializer.Deserialize<RefreshTokenData>(refreshDataJson!);
            if (refreshData != null)
            {
                // Cascade: revoke associated access token
                if (!string.IsNullOrEmpty(refreshData.AccessTokenJti))
                {
                    var ttl = TimeSpan.FromSeconds(AccessTokenTtlSeconds);
                    await _redis.StringSetAsync($"revoked:{refreshData.AccessTokenJti}", "1", ttl);
                }
            }
            await _redis.KeyDeleteAsync(refreshKey);
            return;
        }

        // Try as access token (JWT) - extract jti
        try
        {
            var tokenHandler = new JwtSecurityTokenHandler();
            if (tokenHandler.CanReadToken(token))
            {
                var jwt = tokenHandler.ReadJwtToken(token);
                var jti = jwt.Claims.FirstOrDefault(c => c.Type == JwtRegisteredClaimNames.Jti)?.Value;
                if (!string.IsNullOrEmpty(jti))
                {
                    var exp = jwt.ValidTo;
                    var ttl = exp - DateTime.UtcNow;
                    if (ttl > TimeSpan.Zero)
                    {
                        await _redis.StringSetAsync($"revoked:{jti}", "1", ttl);
                    }
                }
            }
        }
        catch
        {
            // Ignore - idempotent per RFC 7009
        }
    }

    public async Task<bool> IsTokenRevokedAsync(string jti, CancellationToken ct = default)
    {
        var revokedKey = $"revoked:{jti}";
        return await _redis.KeyExistsAsync(revokedKey);
    }

    private string IssueJwt(string jti, string subject, string audience, int ttlSeconds,
        Dictionary<string, object>? additionalClaims = null)
    {
        var now = DateTime.UtcNow;
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Jti, jti),
            new(JwtRegisteredClaimNames.Sub, subject),
            new(JwtRegisteredClaimNames.Iss, _issuer),
            new(JwtRegisteredClaimNames.Aud, audience),
            new(JwtRegisteredClaimNames.Iat, new DateTimeOffset(now).ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64),
        };

        if (additionalClaims != null)
        {
            foreach (var (key, value) in additionalClaims)
            {
                if (value is string strVal && !string.IsNullOrEmpty(strVal))
                    claims.Add(new Claim(key, strVal));
            }
        }

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = now.AddSeconds(ttlSeconds),
            Issuer = _issuer,
            Audience = audience,
            SigningCredentials = _rsaKeyProvider.GetSigningCredentials()
        };

        var tokenHandler = new JwtSecurityTokenHandler();
        var token = tokenHandler.CreateToken(tokenDescriptor);
        return tokenHandler.WriteToken(token);
    }

    private async Task<string> IssueRefreshTokenAsync(
        string userId, string clientId, string[] scopes, string accessTokenJti)
    {
        var refreshToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var refreshData = new RefreshTokenData(userId, clientId, scopes, accessTokenJti);
        var refreshKey = $"refresh:{refreshToken}";
        await _redis.StringSetAsync(refreshKey, JsonSerializer.Serialize(refreshData),
            TimeSpan.FromSeconds(RefreshTokenTtlSeconds));
        return refreshToken;
    }

    private record RefreshTokenData(string UserId, string ClientId, string[] Scopes, string? AccessTokenJti);
}
