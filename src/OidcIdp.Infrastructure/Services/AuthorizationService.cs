using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Domain.Models;
using StackExchange.Redis;

namespace OidcIdp.Infrastructure.Services;

public class AuthorizationService : IAuthorizationService
{
    private readonly IClientRegistry _clientRegistry;
    private readonly ITokenService _tokenService;
    private readonly IDatabase _redis;
    private const int AuthCodeTtlMinutes = 10;

    public AuthorizationService(
        IClientRegistry clientRegistry,
        ITokenService tokenService,
        IConnectionMultiplexer redis)
    {
        _clientRegistry = clientRegistry;
        _tokenService = tokenService;
        _redis = redis.GetDatabase();
    }

    public async Task<AuthorizationRequestResult> ValidateAuthorizationRequestAsync(
        AuthorizationRequest request, CancellationToken ct = default)
    {
        // Validate response_type
        if (request.ResponseType != "code")
            return new AuthorizationRequestResult(false, "unsupported_response_type",
                "Only response_type=code is supported");

        // Validate client_id
        var client = await _clientRegistry.GetClientAsync(request.ClientId, ct);
        if (client == null)
            return new AuthorizationRequestResult(false, "invalid_client", "Client not found");

        // Validate redirect_uri
        if (!_clientRegistry.IsRedirectUriAllowed(client, request.RedirectUri))
            return new AuthorizationRequestResult(false, "invalid_request",
                "redirect_uri not allowed");

        // Validate scope contains openid
        var scopes = request.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (!scopes.Contains("openid"))
            return new AuthorizationRequestResult(false, "invalid_scope",
                "scope must include openid");

        // Validate PKCE if provided
        if (!string.IsNullOrEmpty(request.CodeChallenge))
        {
            if (request.CodeChallengeMethod != "S256")
                return new AuthorizationRequestResult(false, "invalid_request",
                    "Only code_challenge_method=S256 is supported");
        }

        return new AuthorizationRequestResult(true);
    }

    public async Task<string> IssueAuthorizationCodeAsync(
        string userId, AuthorizationRequest request, CancellationToken ct = default)
    {
        var code = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

        var codeData = new AuthCodeData(
            UserId: userId,
            ClientId: request.ClientId,
            Scopes: request.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries),
            RedirectUri: request.RedirectUri,
            CodeChallenge: request.CodeChallenge,
            CodeChallengeMethod: request.CodeChallengeMethod,
            Nonce: request.Nonce,
            IssuedAt: DateTimeOffset.UtcNow
        );

        var codeKey = $"authcode:{code}";
        await _redis.StringSetAsync(codeKey, JsonSerializer.Serialize(codeData),
            TimeSpan.FromMinutes(AuthCodeTtlMinutes));

        return code;
    }

    public async Task<TokenResponse> ExchangeCodeForTokensAsync(
        TokenRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(request.Code))
            return new TokenResponse(Error: "invalid_request", ErrorDescription: "code is required");

        var codeKey = $"authcode:{request.Code}";
        var codeDataJson = await _redis.StringGetAsync(codeKey);

        if (!codeDataJson.HasValue)
        {
            // Code reuse detection: check if it was already used
            var usedKey = $"authcode_used:{request.Code}";
            var wasUsed = await _redis.KeyExistsAsync(usedKey);
            if (wasUsed)
            {
                // Cascade revoke - tokens already issued from this code
                // (In a full implementation, we'd track and revoke those tokens)
                return new TokenResponse(Error: "invalid_grant",
                    ErrorDescription: "Authorization code has already been used");
            }
            return new TokenResponse(Error: "invalid_grant",
                ErrorDescription: "Authorization code not found or expired");
        }

        var codeData = JsonSerializer.Deserialize<AuthCodeData>(codeDataJson!);
        if (codeData == null)
            return new TokenResponse(Error: "invalid_grant", ErrorDescription: "Invalid code data");

        // Validate redirect_uri binding
        if (codeData.RedirectUri != request.RedirectUri)
            return new TokenResponse(Error: "invalid_grant",
                ErrorDescription: "redirect_uri does not match authorization request");

        // Validate PKCE
        if (!string.IsNullOrEmpty(codeData.CodeChallenge))
        {
            if (string.IsNullOrEmpty(request.CodeVerifier))
                return new TokenResponse(Error: "invalid_grant",
                    ErrorDescription: "code_verifier is required");

            var computedChallenge = ComputeCodeChallenge(request.CodeVerifier);
            if (computedChallenge != codeData.CodeChallenge)
                return new TokenResponse(Error: "invalid_grant",
                    ErrorDescription: "code_verifier does not match code_challenge");
        }

        // Delete code (one-time use) and mark as used
        await _redis.KeyDeleteAsync(codeKey);
        await _redis.StringSetAsync($"authcode_used:{request.Code}", "1",
            TimeSpan.FromMinutes(AuthCodeTtlMinutes + 5));

        // Issue tokens
        var context = new TokenIssuanceContext(
            UserId: codeData.UserId,
            ClientId: codeData.ClientId,
            Scopes: codeData.Scopes,
            Nonce: codeData.Nonce
        );

        var tokenSet = await _tokenService.IssueTokenSetAsync(context, ct);
        return new TokenResponse(TokenSet: tokenSet);
    }

    private static string ComputeCodeChallenge(string codeVerifier)
    {
        var bytes = SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier));
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private record AuthCodeData(
        string UserId,
        string ClientId,
        string[] Scopes,
        string RedirectUri,
        string? CodeChallenge,
        string? CodeChallengeMethod,
        string? Nonce,
        DateTimeOffset IssuedAt
    );
}
